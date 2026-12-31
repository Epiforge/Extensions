namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class LambdasReachFurther
{
    static Runner[] Runners(params int[] minutes) =>
        [.. minutes.Select((minutes, i) => new Runner($"runner {i}", minutes))];

    static string Names(IEnumerable<Runner> runners) =>
        string.Join(", ", runners.Select(runner => runner.Name));

    [TestMethod]
    public void ThroughAnElementToAnother()
    {
        var runners = Runners(50, 70, 40);
        var (slow, fast) = (new Runner("slow", 80), new Runner("fast", 30));
        runners[0].Friend = slow;
        runners[1].Friend = fast;
        var befriended = Race.Observe(runners).ObserveWhere(runner => runner.Friend != null && runner.Friend.Minutes < 60);
        var follower = new Follower<Runner>(befriended);
        Assert.AreEqual("runner 1", Names(befriended));
        slow.Minutes = 55;
        Assert.AreEqual("runner 0, runner 1", Names(befriended));
        runners[0].Friend = fast;
        slow.Minutes = 90;
        Assert.AreEqual("runner 0, runner 1", Names(befriended));
        Assert.IsFalse(slow.IsHeard);
        runners[0].Friend = null;
        fast.Minutes = 65;
        Assert.AreEqual("", Names(befriended));
        fast.Minutes = 35;
        Assert.AreEqual("runner 1", Names(follower.Copy));
        runners[0].Friend = slow;
        runners[0].Friend = null;
        Assert.IsFalse(slow.IsHeard);
        befriended.Dispose();
        Assert.IsFalse(fast.IsHeard);
    }

    [TestMethod]
    public void IntoACollectionOfAnElement()
    {
        var runners = Runners(50, 70);
        runners[0].Splits.Add(12);
        runners[1].Splits.Add(20);
        var quick = Race.Observe(runners).ObserveWhere(runner => runner.Splits[0] < 15);
        Assert.AreEqual("runner 0", Names(quick));
        runners[1].Splits[0] = 10;
        Assert.AreEqual("runner 0, runner 1", Names(quick));
        runners[0].Splits.Insert(0, 30);
        Assert.AreEqual("runner 1", Names(quick));
        var all = Race.Observe(runners);
        var (having, longer, first) = (all.ObserveWhere(runner => runner.Splits.Contains(9)), all.ObserveWhere(runner => runner.Splits.Count() > 1), all.ObserveWhere(runner => Math.Max(runner.Splits.First(), 0) == 9));
        runners[1].Splits.Insert(0, 9);
        Assert.AreEqual("runner 1; runner 0, runner 1; runner 1", $"{Names(having)}; {Names(longer)}; {Names(first)}");
    }

    [TestMethod]
    public void IntoWhatAnIndexerYields()
    {
        var shelf = new Shelf();
        var all = Race.Observe(new[] { shelf });
        var own = all.ObserveWhere(shelf => shelf["x"] > 3);
        var further = all.ObserveWhere(shelf => shelf.Itself["x"] > 3);
        shelf.Set("Item[]", 5);
        Assert.AreEqual("1, 1", $"{own.Count}, {further.Count}");
        shelf.Set("Item", 1);
        Assert.AreEqual("0, 0", $"{own.Count}, {further.Count}");
    }

    sealed class Shelf :
        INotifyPropertyChanged
    {
        int held;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Shelf Itself =>
            this;

        public int this[string name] =>
            held;

        public void Set(string announced, int value)
        {
            held = value;
            PropertyChanged?.Invoke(this, new(announced));
        }
    }

    sealed class Shorthand(Expression meaning) :
        Expression
    {
        public override bool CanReduce =>
            true;

        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            meaning.Type;

        public override Expression Reduce() =>
            meaning;
    }

    [TestMethod]
    public void ToWhatTheyCaptured()
    {
        var race = new Race(50, 70, 40, 62);
        var limit = new Runner("limit", 60);
        var invited = new ObservableCollection<string?> { "runner 0", "runner 1" };
        var within = race.All.ObserveWhere(runner => runner.Minutes < limit.Minutes);
        var guests = race.All.ObserveWhere(runner => invited.Contains(runner.Name));
        var captain = new Runner("captain", 0) { Friend = limit };
        var behind = race.All.ObserveWhere(runner => captain.Friend != null && runner.Minutes < captain.Friend.Minutes);
        var follower = new Follower<Runner>(within);
        var told = 0;
        within.CollectionChanged += (_, _) => ++told;
        limit.Minutes = 61;
        Assert.AreEqual(0, told);
        limit.Minutes = 65;
        Assert.AreEqual(1, told);
        limit.Minutes = 45;
        Assert.AreEqual("runner 2", Names(within));
        CollectionAssert.AreEqual(within.ToList(), follower.Copy);
        Assert.AreEqual(0, follower.Resets);
        invited.Add("runner 3");
        Assert.AreEqual("runner 0, runner 1, runner 3", Names(guests));
        Assert.AreEqual("runner 2", Names(behind));
        captain.Friend = null;
        Assert.AreEqual("", Names(behind));
        within.Dispose();
        Assert.IsFalse(limit.IsHeard);
    }

    [TestMethod]
    public void ToWhatTheyCapturedThoughItMovesMany()
    {
        var runners = Runners([.. Enumerable.Range(0, 1000).Select(i => i % 100)]);
        var limit = new Runner("limit", 10);
        var all = Race.Observe(runners);
        var within = all.ObserveWhere(runner => runner.Minutes < limit.Minutes);
        var ranked = all.ObserveOrderBy((runner => runner.Minutes < limit.Minutes, false), (runner => runner.Minutes, false));
        var followers = new[] { new Follower<Runner>(within), new Follower<Runner>(ranked) };
        limit.Minutes = 60;
        CollectionAssert.AreEqual(runners.Where(runner => runner.Minutes < 60).ToList(), within.ToList());
        CollectionAssert.AreEqual(within.ToList(), followers[0].Copy);
        CollectionAssert.AreEqual(runners.OrderBy(runner => runner.Minutes < 60).ThenBy(runner => runner.Minutes).Select(runner => runner.Minutes).ToList(), ranked.Select(runner => runner.Minutes).ToList());
        CollectionAssert.AreEqual(ranked.ToList(), followers[1].Copy);
    }

    [TestMethod]
    public void ToWhatTheyCapturedSoThatNeighborsComeAndGoTogether()
    {
        var runners = Runners([.. Enumerable.Range(0, 1000)]);
        var limit = new Runner("limit", 10);
        var all = Race.Observe(runners);
        var told = new List<string>();
        void Follow(string name, IObservableCollectionQuery<Runner> query) =>
            query.CollectionChanged += (_, e) => told.Add($"{name} {e.Action} {(e.NewItems ?? e.OldItems)?.Count}");
        Follow("within", all.ObserveWhere(runner => runner.Minutes < limit.Minutes));
        Follow("near", all.ObserveWhere(runner => runner.Minutes >= limit.Minutes && runner.Minutes < limit.Minutes + 50));
        Follow("ranked", all.ObserveOrderBy((runner => runner.Minutes < limit.Minutes, false), (runner => runner.Minutes, false)));
        limit.Minutes = 60;
        Assert.AreEqual("near Add 50, near Remove 50, ranked Move 50, within Add 50", string.Join(", ", told.OrderBy(one => one)));
    }

    [TestMethod]
    public void IntoAnElementWhichIsAList()
    {
        var lists = new ObservableCollection<ObservableCollection<int>> { new() { 1 }, new() { 2 } };
        var all = Race.Observe(lists);
        var having = all.ObserveWhere(list => list.Contains(9));
        var large = all.ObserveWhere(list => list.Sum() > 9);
        var first = all.ObserveWhere(list => list[0] == 9);
        lists[1].Insert(0, 9);
        CollectionAssert.AreEqual(new[] { lists[1] }, having.ToList());
        CollectionAssert.AreEqual(new[] { lists[1] }, large.ToList());
        CollectionAssert.AreEqual(new[] { lists[1] }, first.ToList());
        lists[1].RemoveAt(0);
        Assert.AreEqual(0, having.Count + large.Count + first.Count);
    }

    [TestMethod]
    public void ToWhatTheyCapturedWhichShufflesAll()
    {
        var runners = Runners([.. Enumerable.Range(0, 101)]);
        var factor = new Runner("factor", 1);
        var ranked = Race.Observe(runners).ObserveOrderBy(runner => runner.Minutes * factor.Minutes % 101);
        var follower = new Follower<Runner>(ranked);
        foreach (var minutes in new[] { 2, 100, 51, 7, 1 })
        {
            factor.Minutes = minutes;
            CollectionAssert.AreEqual(runners.OrderBy(runner => runner.Minutes * minutes % 101).ToList(), ranked.ToList());
            CollectionAssert.AreEqual(ranked.ToList(), follower.Copy);
        }
    }

    [TestMethod]
    public void ButNotIntoALambdaWhichTheyCouldNotFollow()
    {
        var all = Race.Observe(Runners(50, 70));
        Assert.ThrowsExactly<NotSupportedException>(() => all.ObserveWhere(runner => runner.Splits.Any(split => split > 10)));
        Assert.ThrowsExactly<NotSupportedException>(() => all.ObserveOrderBy(runner => runner.Splits.Count(split => split > 10)));
        Assert.ThrowsExactly<NotSupportedException>(() => all.ObserveSum(runner => runner.Splits.Count(split => split > 10)));
        Assert.ThrowsExactly<NotSupportedException>(() => all.ObserveSum(runner => new MemoryStream { Position = runner.Minutes }.Position));
    }

    [NotByTheGraph("The graph refuses nodes which C# doesn't write")]
    [TestMethod]
    public void IntoALambdaWhichIsInvokedWhereItStands()
    {
        var runners = Runners(50, 70);
        Expression<Func<Runner, bool>> isFast = one => one.Minutes < 60;
        var runner = Expression.Parameter(typeof(Runner));
        var slow = Race.Observe(runners).ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.Not(Expression.Invoke(isFast, runner)), runner));
        var shortly = Race.Observe(runners).ObserveWhere(Expression.Lambda<Func<Runner, bool>>(new Shorthand(Expression.GreaterThan(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Constant(60))), runner));
        runners[0].Minutes = 65;
        CollectionAssert.AreEqual(runners.ToList(), slow.ToList());
        CollectionAssert.AreEqual(runners.ToList(), shortly.ToList());
    }

    [NotByTheGraph("The graph refuses a catch which names what it caught or has a filter")]
    [TestMethod]
    public void AndEachTryIsToldFromAnother()
    {
        var runner = Expression.Parameter(typeof(Runner));
        var quotient = Expression.Divide(Expression.Constant(100), Expression.Property(runner, nameof(Runner.Minutes)));
        var count = Expression.Property(runner, nameof(Runner.TimesAsked));
        Expression Trying(Type caught, int otherwise) =>
            Expression.TryCatch(quotient, Expression.Catch(caught, Expression.Constant(otherwise)));
        Expression[] all =
        [
            Trying(typeof(DivideByZeroException), 1),
            Trying(typeof(DivideByZeroException), 2),
            Trying(typeof(InvalidOperationException), 2),
            Expression.TryCatch(quotient, Expression.Catch(typeof(InvalidOperationException), Expression.Constant(1)), Expression.Catch(typeof(ArithmeticException), Expression.Constant(3))),
            Expression.TryCatch(quotient, Expression.Catch(typeof(DivideByZeroException), Expression.Constant(1), Expression.Constant(false)), Expression.Catch(typeof(ArithmeticException), Expression.Constant(4))),
            Expression.TryFinally(quotient, Expression.Constant(1)),
            Expression.TryFault(quotient, Expression.Constant(1)),
            Expression.TryCatch(Expression.TryCatch(quotient, Expression.Catch(typeof(InvalidOperationException), count)), Expression.Catch(typeof(DivideByZeroException), Expression.Constant(5)))
        ];
        var observer = new ExpressionObserver();
        var one = new Runner("a", 0);
        var observed = all.Concat(all).Select(body => observer.Observe(Expression.Lambda<Func<Runner, int>>(body, runner), one)).ToArray();
        string Shown() =>
            string.Join(", ", observed.Select(each => each.Evaluation.Fault is null ? $"{each.Evaluation.Result}" : "-"));
        Assert.AreEqual("1, 2, -, 3, 4, -, -, 5, 1, 2, -, 3, 4, -, -, 5", Shown());
        one.Minutes = 50;
        Assert.AreEqual(string.Join(", ", Enumerable.Repeat(2, 16)), Shown());
    }

    [TestMethod]
    public void AndEachInitializerIsToldFromAnother()
    {
        var inner = typeof(Node).GetProperty(nameof(Node.Next))!;
        var value = typeof(Node).GetProperty(nameof(Node.Value))!;
        var runner = Expression.Parameter(typeof(Runner));
        MemberAssignment Value(int more) =>
            Expression.Bind(value, Expression.Add(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Constant(more)));
        Expression Making(params MemberBinding[] bindings) =>
            Expression.MemberInit(Expression.New(typeof(Node).GetConstructor([typeof(int)])!, Expression.Constant(2)), bindings);
        var outside = Making(Expression.MemberBind(inner, Expression.MemberBind(inner, Value(1)), Value(2)));
        var inside = Making(Expression.MemberBind(inner, Expression.MemberBind(inner, Value(1), Value(2))));
        var observer = new ExpressionObserver();
        var results = new[] { outside, inside }.Select(body => observer.Observe(Expression.Lambda<Func<Runner, Node>>(body, runner), new Runner("a", 10)).Evaluation.Result);
        Assert.AreEqual("0 12 11, 0 0 12", string.Join(", ", results));
    }

    sealed class Node
    {
        public Node(int more) =>
            Next = more > 0 ? new(more - 1) : null;

        public Node? Next { get; }

        public int Value { get; set; }

        public override string ToString() =>
            Next is null ? $"{Value}" : $"{Value} {Next}";
    }

    [TestMethod]
    public void WhichMayBeGivenItsArgumentInAnyWay()
    {
        var observer = new ExpressionObserver();
        Expression<Func<Runner, int>> lambda = runner => runner.Minutes;
        var results = Enumerable.Range(1, 3).SelectMany(minutes => new[]
        {
            observer.Observe(lambda, new Runner("a", minutes)).Evaluation.Result,
            observer.Observe<int>(lambda, new Runner("b", minutes * 10)).Evaluation.Result,
            observer.Observe<object>(lambda, new Runner("c", minutes * 100)).Evaluation.Result
        });
        Assert.AreEqual("1, 10, 100, 2, 20, 200, 3, 30, 300", string.Join(", ", results));
    }

    [TestMethod]
    public void WhichIsNotHeldForThat()
    {
        var observer = new ExpressionObserver();
        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Observed()
        {
            var captured = new Runner("captured", 1);
            Expression<Func<Runner, int>> lambda = runner => runner.Minutes + captured.Minutes;
            using var observed = observer.Observe(lambda, new Runner("a", 1));
            Assert.AreEqual(2, observed.Evaluation.Result);
            return new(captured);
        }
        var reference = Observed();
        for (var i = 0; i < 10 && reference.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(reference.IsAlive);
        GC.KeepAlive(observer);
    }

#if NET10_0_OR_GREATER
    [NotByTheGraph("The graph isn't meant to be sparing with memory or compilations")]
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(0)]
    public void AndTheSameOneIsReadOnlyOnce(int arguments)
    {
        var observer = new ExpressionObserver();
        var parameters = Enumerable.Range(0, Math.Max(arguments, 1)).Select(_ => Expression.Parameter(typeof(Runner))).ToArray();
        var body = (Expression)Expression.Property(parameters[^1], nameof(Runner.Minutes));
        Expression<Func<int, int>> more = taken => taken + 1;
        for (var i = 0; i < 20; ++i)
            body = Expression.Invoke(more, body);
        var lambda = Expression.Lambda(body, parameters);
        long Bytes(int minutes)
        {
            var one = new Runner("a", minutes);
            var before = GC.GetAllocatedBytesForCurrentThread();
            IObservableExpression<int> observed = lambda switch
            {
                Expression<Func<Runner, int>> ofOne when arguments == 1 => observer.Observe(ofOne, one),
                Expression<Func<Runner, Runner, int>> ofTwo => observer.Observe(ofTwo, one, one),
                Expression<Func<Runner, Runner, Runner, int>> ofThree => observer.Observe(ofThree, one, one, one),
                _ => observer.Observe<int>(lambda, one)
            };
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(minutes + 20, observed.Evaluation.Result);
            one.Minutes = 0;
            Assert.AreEqual(20, observed.Evaluation.Result);
            return bytes;
        }
        Bytes(1);
        Bytes(2);
        Assert.IsLessThan(3000, Bytes(3));
    }

    [NotByTheGraph("The graph isn't meant to be sparing with memory or compilations")]
    [TestMethod]
    public void AndAnEqualOneIsCompiledOnlyOnce()
    {
        var observer = new ExpressionObserver();
        var one = new Runner("a", 5);
        long Bytes()
        {
            var runner = Expression.Parameter(typeof(Runner));
            var lambda = Expression.Lambda<Func<Runner, int>>(Expression.TryCatch(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Catch(typeof(Exception), Expression.Constant(0))), runner);
            var before = GC.GetAllocatedBytesForCurrentThread();
            observer.Observe(lambda, one);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Bytes();
        Bytes();
        var bytes = Bytes();
        Assert.IsLessThan(3000, bytes);
    }
#endif

    [TestMethod]
    public void ToWhatTheyCapturedWhichDoesNotSuitAll()
    {
        var runners = Runners([.. Enumerable.Range(0, 1000).Select(i => i % 10)]);
        var limit = new Runner("limit", 5);
        var all = Race.Observe(runners);
        var others = all.ObserveWhere(runner => runner.Minutes != limit.Minutes);
        var ranked = all.ObserveOrderBy(runner => 100 / (runner.Minutes - limit.Minutes));
        var followers = new[] { new Follower<Runner>(others), new Follower<Runner>(ranked) };
        foreach (var minutes in new[] { 7, 4, 20, 0 })
        {
            limit.Minutes = minutes;
            CollectionAssert.AreEqual(runners.Where(runner => runner.Minutes != minutes).ToList(), others.ToList());
            CollectionAssert.AreEqual(others.Select(runner => 100 / (runner.Minutes - minutes)).OrderBy(one => one).ToList(), ranked.Select(runner => 100 / (runner.Minutes - minutes)).ToList());
            CollectionAssert.AreEqual(others.ToList(), followers[0].Copy);
            CollectionAssert.AreEqual(ranked.ToList(), followers[1].Copy);
        }
    }

    [TestMethod]
    public void ToWhatTheyCapturedWhichDecidesAnOrder()
    {
        var runners = Runners([.. Enumerable.Range(0, 1000).Select(i => i % 7)]);
        var captain = new Runner("captain", 0);
        var ranked = Race.Observe(runners).ObserveOrderBy((runner => runner == captain.Friend, true), (runner => runner.Minutes, false));
        var follower = new Follower<Runner>(ranked);
        var told = 0;
        ranked.CollectionChanged += (_, _) => ++told;
        captain.Friend = runners[500];
        Assert.AreSame(runners[500], ranked[0]);
        Assert.AreEqual(1, told);
        captain.Friend = runners[300];
        CollectionAssert.AreEqual(ranked.ToList(), follower.Copy);
        Assert.AreSame(runners[300], ranked[0]);
        Assert.IsTrue(ranked.Skip(1).Zip(ranked.Skip(2)).All(pair => pair.First.Minutes <= pair.Second.Minutes));
        Assert.AreEqual(0, follower.Resets);
    }

    [TestMethod]
    public void EachToWhatItCapturedItself()
    {
        var race = new Race(50, 70, 40);
        IObservableCollectionQuery<Runner> Within(int limit) =>
            race.All.ObserveWhere(runner => runner.Minutes < limit);
        var few = Within(45);
        var all = Within(75);
        race.Runners[0].Minutes = 44;
        Assert.AreEqual("runner 0, runner 2", Names(few));
        Assert.AreEqual("runner 0, runner 1, runner 2", Names(all));
        Assert.AreEqual("runner 1", Names(race.All.ObserveWhere(runner => runner.Name == "runner 1")));
        Assert.AreEqual("runner 2", Names(race.All.ObserveWhere(runner => runner.Name == "runner 2")));
    }

    [TestMethod]
    public void ToOneThingFromSeveralQueriesOfWhichOneTakesAnElementOut()
    {
        var race = new Race(50, 70);
        var friend = new Runner("friend", 30);
        race.Runners[0].Friend = friend;
        var first = race.Runners[0];
        var slow = race.All.ObserveWhere(runner => runner.Friend!.Minutes > 60 || runner.Minutes > 60);
        slow.CollectionChanged += (_, e) => race.Runners.Remove(first);
        var quick = race.All.ObserveWhere(runner => runner.Friend!.Minutes < 60);
        friend.Minutes = 90;
        Assert.AreEqual("", Names(quick));
        race.AssertIsRight();
    }
}
