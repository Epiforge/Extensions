namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class AnObjectIsHeardOnce
{
    readonly List<string> heard = [];
    readonly CollectionObserver observer = new();
    readonly Loud loud = new() { Number = 1 };
    readonly Shared shared = [1, 2, 3];

    ObservableCollection<int> SharedBy(int number) =>
        number < 0 ? [] : shared;

    IObservableCollectionQuery<Loud> InAListOfItsOwn() =>
        observer.ObserveReadOnlyList(new ObservableCollection<Loud> { loud });

    List<IDisposable> Make(string kind, int count) =>
        kind switch
        {
            "an element of many lists" => [.. Enumerable.Range(0, count).Select(number => InAListOfItsOwn().ObserveWhere(one => one.Number > number))],
            "an element in many places" => [observer.ObserveReadOnlyList(new ObservableCollection<Loud>(Enumerable.Repeat(loud, count))).ObserveSum(one => one.Number)],
            "an object many queries read" => [.. Enumerable.Range(0, count).Select(number => observer.ObserveReadOnlyList(new ObservableCollection<int> { number }).ObserveWhere(one => one > loud.Number))],
            "an object many observations read" => [.. Enumerable.Range(0, count).Select(number => observer.ExpressionObserver.Observe(() => loud.Number + number))],
            _ => [observer.ObserveReadOnlyList(new ObservableCollection<int>(Enumerable.Range(0, count))).ObserveSelect(number => SharedBy(number).Count + number)]
        };

    int HandlersFor(string kind) =>
        kind is "a list many elements read" ? shared.Handlers : loud.Handlers;

    /// <summary>
    /// However many read it, and none once they are gone
    /// </summary>
    [NotByTheGraph("The graph has a handler of its own for each object it reads, and doesn't ask one again which refused")]
    [TestMethod]
    [DataRow("an element of many lists")]
    [DataRow("an element in many places")]
    [DataRow("an object many queries read")]
    [DataRow("an object many observations read")]
    [DataRow("a list many elements read")]
    public void HoweverManyReadIt(string kind)
    {
        var made = Make(kind, 50);
        Assert.AreEqual(1, HandlersFor(kind));
        made[0].Dispose();
        Assert.AreEqual(made.Count > 1 ? 1 : 0, HandlersFor(kind));
        foreach (var one in made)
            one.Dispose();
        Assert.AreEqual(0, HandlersFor(kind));
    }

    IObservableScalarQuery<int> Telling(string name)
    {
        var sum = InAListOfItsOwn().ObserveSum(one => one.Number);
        sum.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(sum.Evaluation))
                heard.Add($"{name} {sum.Evaluation.Result}");
        };
        return sum;
    }

    void Expect(params string[] expected) =>
        Assert.AreEqual(string.Join(", ", expected), string.Join(", ", heard));

    /// <summary>
    /// In the order they came, one which came back being the last
    /// </summary>
    [TestMethod]
    public void AndTellsThoseWhoReadItInOrder()
    {
        using var first = Telling("first");
        var second = Telling("second");
        using var third = Telling("third");
        loud.Number = 2;
        second.Dispose();
        using var again = Telling("again");
        loud.Number = 3;
        Expect("first 2", "second 2", "third 2", "first 3", "third 3", "again 3");
    }

    [TestMethod]
    public void AndTellsManyInOrder()
    {
        var those = Enumerable.Range(0, 100).Select(number => Telling($"{number}")).ToList();
        foreach (var number in Enumerable.Range(20, 30))
            those[number].Dispose();
        loud.Number = 2;
        Expect([.. Enumerable.Range(0, 100).Where(number => number is < 20 or >= 50).Select(number => $"{number} 2")]);
    }

    /// <summary>
    /// What is made in a handler has read what is there now, and is told only of what comes after
    /// </summary>
    [TestMethod]
    public void AndDoesNotTellWhoeverJoinsMeanwhile()
    {
        IDisposable? late = null;
        using var first = Telling("first");
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(first.Evaluation))
                late ??= Telling("late");
        };
        using var last = Telling("last");
        loud.Number = 2;
        Expect("first 2", "last 2");
        loud.Number = 3;
        Expect("first 2", "last 2", "first 3", "last 3", "late 3");
        late!.Dispose();
    }

    [TestMethod]
    public void AndDoesNotTellWhoeverLeftMeanwhile()
    {
        using var first = Telling("first");
        var second = Telling("second");
        using var last = Telling("last");
        first.PropertyChanged += (_, _) => second.Dispose();
        loud.Number = 2;
        Expect("first 2", "last 2");
    }

    /// <summary>
    /// A change made in a handler is told to whoever is there by then, and the one before goes on only to those who were there when it began and still are
    /// </summary>
    [TestMethod]
    public void AndTellsAChangeInsideAChange()
    {
        IDisposable? late = null;
        using var first = Telling("first");
        var second = Telling("second");
        using var last = Telling("last");
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not nameof(first.Evaluation) || late is not null)
                return;
            late = Telling("late");
            second.Dispose();
            loud.Number = 3;
        };
        loud.Number = 2;
        Expect("first 2", "last 3", "late 3", "first 3");
        Assert.AreEqual(1, loud.Handlers);
        late!.Dispose();
    }

    /// <summary>
    /// One disposed of by another thread while the change is told isn't told any more
    /// </summary>
    [TestMethod]
    [Timeout(60_000)]
    public void AndDoesNotTellWhoeverAnotherThreadDisposedOf()
    {
        using var first = Telling("first");
        var second = Telling("second");
        using var last = Telling("last");
        first.PropertyChanged += (_, _) =>
        {
            var thread = new Thread(second.Dispose);
            thread.Start();
            thread.Join();
        };
        loud.Number = 2;
        Expect("first 2", "last 2");
        Assert.AreEqual(1, loud.Handlers);
    }

    /// <summary>
    /// A list a lambda reads itself is told of before whoever came to read it later, though another lambda read it first
    /// </summary>
    [NotByTheGraph("The graph has a handler of its own for each object it reads, and doesn't ask one again which refused")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndAListIsHeardBeforeWhoeverReadsItsQuery(bool isReadBefore)
    {
        var alone = new ObservableCollection<int> { 0 };
        using var before = isReadBefore ? observer.ObserveReadOnlyList(alone).ObserveSelect(one => one + shared.Sum()) : null;
        using var query = observer.ObserveReadOnlyList(shared);
        using var both = observer.ObserveReadOnlyList(alone).ObserveSelect(one => 100 * shared.Sum() + query.Sum());
        both.CollectionChanged += (_, _) => heard.Add($"{both[0]}");
        shared.Add(4);
        Expect("1010");
    }

    [NotByTheGraph("The graph has a handler of its own for each object it reads, and doesn't ask one again which refused")]
    [TestMethod]
    public void AndAListWhichIsReadAndObserved()
    {
        using var query = observer.ObserveReadOnlyList(shared);
        using var sums = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2 }).ObserveSelect(one => one + shared.Sum());
        Assert.AreEqual(1, shared.Handlers);
    }

    /// <summary>
    /// A handler of the app's comes after all which read the object, if it came after the first of them
    /// </summary>
    [TestMethod]
    public void AndHasTheAppsHandlersWhereTheFirstCame()
    {
        loud.PropertyChanged += (_, _) => heard.Add("before");
        using var first = Telling("first");
        loud.PropertyChanged += (_, _) => heard.Add("after");
        using var second = Telling("second");
        loud.Number = 2;
        Expect("before", "first 2", "second 2", "after");
    }

    /// <summary>
    /// A lambda which gets to an object in two ways has it told once, and goes on hearing it when one of them ends
    /// </summary>
    [TestMethod]
    public void AndByEachWayALambdaGetsThere()
    {
        var pair = new Pair { Left = loud, Right = loud };
        using var sum = observer.ExpressionObserver.Observe(() => pair.Left.Number + pair.Right.Number);
        Assert.AreEqual(1, loud.Handlers);
        pair.Left = new() { Number = 10 };
        loud.Number = 2;
        Assert.AreEqual(12, sum.Evaluation.Result);
        pair.Right = pair.Left;
        Assert.AreEqual(0, loud.Handlers);
    }

    /// <summary>
    /// Whoever it refused is told as well once it lets somebody hear it, and sees what they missed
    /// </summary>
    [NotByTheGraph("The graph tells those who read an object in the order in which they first did, though it refused one of them")]
    [TestMethod]
    public void AndIsAskedAgainIfItRefused()
    {
        loud.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        var refused = Telling("refused");
        loud.Number = 2;
        Expect();
        using var heardOf = Telling("heard");
        Expect("refused 2");
        loud.Number = 3;
        Expect("refused 2", "heard 3", "refused 3");
        Assert.AreEqual(1, loud.Handlers);
        refused.Dispose();
        loud.Number = 4;
        Expect("refused 2", "heard 3", "refused 3", "heard 4");
        heardOf.Dispose();
        Assert.AreEqual(0, loud.Handlers);
    }

    /// <summary>
    /// Also where another place of it in the same list is the one which has it asked
    /// </summary>
    [TestMethod]
    public void AndIsAskedAgainForEachPlaceItTakes()
    {
        loud.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        var list = new ObservableCollection<Loud> { loud };
        using var sum = observer.ObserveReadOnlyList(list).ObserveSum(one => one.Number);
        loud.Number = 2;
        Assert.AreEqual(1, sum.Evaluation.Result);
        list.Add(loud);
        Assert.AreEqual(4, sum.Evaluation.Result);
        loud.Number = 5;
        Assert.AreEqual(10, sum.Evaluation.Result);
        Assert.AreEqual(1, loud.Handlers);
    }

    /// <summary>
    /// Also where it refused only after it took the handler
    /// </summary>
    [TestMethod]
    public void AndIsHeardOnceThoughItRefusedTooLate()
    {
        loud.LateRefusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        using var one = observer.ObserveReadOnlyList(new ObservableCollection<int> { 0 });
        using (var first = one.ObserveSelect(_ => loud.Number))
        using (var second = one.ObserveSelect(_ => loud.Number + 1))
        {
            loud.Number = 3;
            Assert.AreEqual((3, 4, 1), (first[0], second[0], loud.Handlers));
        }
        Assert.AreEqual(0, loud.Handlers);
    }

    /// <summary>
    /// Also where it is given to another lambda
    /// </summary>
    [TestMethod]
    public void AndIsAskedAgainForWhatALambdaIsGiven()
    {
        shared.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        Expression<Func<int, int>> first = sum => sum + 1, second = sum => sum + 2;
        Expression<Func<int, int>> sum = _ => shared.Sum();
        IObservableCollectionQuery<int> given(Expression<Func<int, int>> lambda) =>
            observer.ObserveReadOnlyList(new ObservableCollection<int> { 0 }).ObserveSelect(Expression.Lambda<Func<int, int>>(Expression.Invoke(lambda, sum.Body), sum.Parameters));
        using var refused = given(first);
        shared.Add(10);
        using var other = given(second);
        Assert.AreEqual((17, 18), (refused[0], other[0]));
        shared.Add(10);
        Assert.AreEqual((27, 28), (refused[0], other[0]));
    }

    /// <summary>
    /// Also where a handler told of that waits for another thread which reads the object too
    /// </summary>
    [TestMethod]
    public void AndAHandlerMayWaitForAnotherWhoReadsIt()
    {
        shared.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        var holder = new[] { shared };
        Expression<Func<int, int>> sum = _ => holder[0].Sum();
        var one = observer.ObserveReadOnlyList(new ObservableCollection<int> { 0 });
        IObservableCollectionQuery<int> more(int number) =>
            one.ObserveSelect(Expression.Lambda<Func<int, int>>(Expression.Add(sum.Body, Expression.Constant(number)), sum.Parameters));
        using var refused = one.ObserveSelect(_ => shared.Sum());
        shared.Add(10);
        var hasFinished = new List<bool>();
        refused.CollectionChanged += (_, _) => hasFinished.Add(Task.Run(() => more(3).Dispose()).Wait(TimeSpan.FromSeconds(5)));
        using var other = more(2);
        CollectionAssert.AreEqual(new[] { true }, hasFinished);
        Assert.AreEqual((16, 18), (refused[0], other[0]));
    }

    /// <summary>
    /// Only once it no longer refuses do the others have to read it again
    /// </summary>
    [TestMethod]
    public void ButOneWhichAlwaysRefusesIsReadOnlyByWhoeverComes()
    {
        loud.Refusals = int.MaxValue;
        observer.UnhandledException += (_, e) => e.Handled = true;
        var pairs = new ObservableCollection<Tuple<Loud>>(Enumerable.Range(0, 50).Select(_ => Tuple.Create(loud)));
        using var all = observer.ObserveReadOnlyList(pairs);
        using var numbers = all.ObserveSelect(pair => pair.Item1.Number);
        var before = loud.Reads;
        pairs.Add(Tuple.Create(loud));
        Assert.IsLessThanOrEqualTo(2, loud.Reads - before);
        Assert.AreEqual(1, numbers[50]);
        before = loud.Reads;
        using var again = all.ObserveSum(pair => pair.Item1.Number);
        Assert.AreEqual(51, again.Evaluation.Result);
        Assert.IsLessThanOrEqualTo(102, loud.Reads - before);
    }

    /// <summary>
    /// Also where another expression reads it only once something else changed
    /// </summary>
    [TestMethod]
    public void AndIsAskedAgainWhenAPathComesToIt()
    {
        loud.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        var others = new ObservableCollection<Loud> { new() { Number = 7 } };
        using var one = observer.ObserveReadOnlyList(new ObservableCollection<int> { 0 });
        using var refused = one.ObserveSelect(_ => loud.Number);
        using var other = one.ObserveSelect(_ => others[0].Number);
        loud.Number = 2;
        Assert.AreEqual((1, 7), (refused[0], other[0]));
        others[0] = loud;
        Assert.AreEqual((2, 2), (refused[0], other[0]));
        loud.Number = 3;
        Assert.AreEqual((3, 3), (refused[0], other[0]));
    }

    /// <summary>
    /// Also where another query over the same list is
    /// </summary>
    [TestMethod]
    public void AndIsAskedAgainForAllQueriesOverAList()
    {
        loud.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        using var all = InAListOfItsOwn();
        using var first = all.ObserveSum(one => one.Number);
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(first.Evaluation))
                heard.Add($"first {first.Evaluation.Result}");
        };
        loud.Number = 2;
        Assert.AreEqual(1, first.Evaluation.Result);
        using var second = all.ObserveMax(one => one.Number);
        Expect("first 2");
        Assert.AreEqual(2, second.Evaluation.Result);
        loud.Number = 3;
        Expect("first 2", "first 3");
        Assert.AreEqual(3, second.Evaluation.Result);
        Assert.AreEqual(1, loud.Handlers);
    }

    /// <summary>
    /// One which is gone when it lets somebody hear it is left alone
    /// </summary>
    [TestMethod]
    public void ButNotForThoseWhoAreGone()
    {
        loud.Refusals = 1;
        observer.UnhandledException += (_, e) => e.Handled = true;
        Telling("gone").Dispose();
        using (Telling("heard"))
        {
            loud.Number = 2;
            Expect("heard 2");
            Assert.AreEqual(1, loud.Handlers);
        }
        Assert.AreEqual(0, loud.Handlers);
    }

    /// <summary>
    /// While one thread is adding its handler, another which reads the same object neither waits for it nor misses what comes next
    /// </summary>
    [TestMethod]
    [NotByTheGraph("it adds a handler while it holds its lock")]
    [Timeout(60_000)]
    public void AndNobodyWaitsForAnothersHandler()
    {
        using var isAdding = new ManualResetEventSlim();
        using var mayAdd = new ManualResetEventSlim();
        IObservableScalarQuery<int>? slow = null;
        loud.Adding = () =>
        {
            loud.Adding = null;
            isAdding.Set();
            mayAdd.Wait();
        };
        var thread = new Thread(() => slow = InAListOfItsOwn().ObserveSum(one => one.Number));
        thread.Start();
        isAdding.Wait();
        using var quick = InAListOfItsOwn().ObserveSum(one => one.Number);
        loud.Number = 2;
        Assert.AreEqual(2, quick.Evaluation.Result);
        mayAdd.Set();
        thread.Join();
        Assert.AreEqual(1, loud.Handlers);
        loud.Number = 3;
        Assert.AreEqual(3, quick.Evaluation.Result);
        Assert.AreEqual(3, slow!.Evaluation.Result);
        quick.Dispose();
        slow.Dispose();
        Assert.AreEqual(0, loud.Handlers);
    }

    public sealed class Pair :
        INotifyPropertyChanged
    {
        Loud left = new();
        Loud right = new();

        public Loud Left
        {
            get => left;
            set
            {
                left = value;
                PropertyChanged?.Invoke(this, new(nameof(Left)));
            }
        }

        public Loud Right
        {
            get => right;
            set
            {
                right = value;
                PropertyChanged?.Invoke(this, new(nameof(Right)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Loud :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int number;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Refusals > 0)
                {
                    --Refusals;
                    throw new InvalidOperationException("not now");
                }
                Adding?.Invoke();
                handlers += value;
                if (LateRefusals > 0)
                {
                    --LateRefusals;
                    throw new InvalidOperationException("too late");
                }
            }
            remove => handlers -= value;
        }

        public Action? Adding { get; set; }

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public int Number
        {
            get
            {
                ++Reads;
                return number;
            }
            set
            {
                number = value;
                handlers?.Invoke(this, new(nameof(Number)));
            }
        }

        public int LateRefusals { get; set; }

        public int Reads { get; private set; }

        public int Refusals { get; set; }
    }

    public sealed class Shared :
        ObservableCollection<int>
    {
        public int Handlers { get; private set; }

        public int Refusals { get; set; }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                if (Refusals > 0)
                {
                    --Refusals;
                    throw new InvalidOperationException("not now");
                }
                ++Handlers;
                base.CollectionChanged += value;
            }
            remove
            {
                --Handlers;
                base.CollectionChanged -= value;
            }
        }

        protected override event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                ++Handlers;
                base.PropertyChanged += value;
            }
            remove
            {
                --Handlers;
                base.PropertyChanged -= value;
            }
        }
    }
}
