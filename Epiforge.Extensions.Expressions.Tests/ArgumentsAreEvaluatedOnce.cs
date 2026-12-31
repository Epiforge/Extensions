namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// The arguments of a lambda which is invoked where it stands, as C# has it
/// </summary>
[TestClass]
public class ArgumentsAreEvaluatedOnce
{
    static readonly List<string> said = [];

    static readonly ParameterExpression runner = Expression.Parameter(typeof(Runner));

    static readonly Expression minutes = Expression.Property(runner, nameof(Runner.Minutes));

    static readonly Expression friend = Expression.Property(runner, nameof(Runner.Friend));

    static Expression<Func<Runner, TResult>> Invoking<TResult>(LambdaExpression lambda, params Expression[] arguments) =>
        Expression.Lambda<Func<Runner, TResult>>(Expression.Invoke(lambda, arguments), runner);

    static int Say(string what, int value)
    {
        said.Add(what);
        return value;
    }

    static int CountAsked(Runner one, Action act)
    {
        var count = 0;
        one.Asked = () => ++count;
        act();
        one.Asked = null;
        return count;
    }

    [TestMethod]
    [DataRow(0, 7)]
    [DataRow(1, 8)]
    [DataRow(2, 16)]
    public void HoweverOftenTheyAreUsed(int uses, int expected)
    {
        Expression<Func<int, int>> lambda = uses switch
        {
            0 => _ => 7,
            1 => taken => taken,
            _ => taken => taken + taken
        };
        var one = new Runner("a", 5);
        var observed = new ExpressionObserver().Observe(Invoking<int>(lambda, minutes), one);
        Assert.AreEqual(1, CountAsked(one, () => one.Minutes = 8));
        Assert.AreEqual(expected, observed.Evaluation.Result);
    }

    [TestMethod]
    public void AlsoWhereInvocationsAreNested()
    {
        Expression<Func<int, int>> further = taken => taken > 0 ? taken + 1 : taken - 1;
        var nested = minutes;
        for (var i = 0; i < 10; ++i)
            nested = Expression.Invoke(further, nested);
        Expression<Func<int, int, int>> less = (first, second) => first - second;
        var one = new Runner("a", 5);
        var observed = new ExpressionObserver().Observe(Expression.Lambda<Func<Runner, int>>(Expression.Invoke(less, Expression.Invoke(further, Expression.Constant(-5)), nested), runner), one);
        Assert.AreEqual(-21, observed.Evaluation.Result);
        Assert.AreEqual(1, CountAsked(one, () => one.Minutes = -5));
        Assert.AreEqual(9, observed.Evaluation.Result);
    }

    [TestMethod]
    public void InTheirOrder()
    {
        Expression<Func<int, int, int>> backward = (first, second) => second - first;
        Expression<Func<Runner, int>> one = taken => Say("one", taken.Minutes);
        Expression<Func<Runner, int>> two = taken => Say("two", taken.Minutes * 2);
        said.Clear();
        var observed = new ExpressionObserver().Observe(Invoking<int>(backward, Expression.Invoke(one, runner), Expression.Invoke(two, runner)), new Runner("a", 5));
        Assert.AreEqual("one, two", string.Join(", ", said));
        Assert.AreEqual(5, observed.Evaluation.Result);
    }

    [TestMethod]
    public void AndWhatTheyThrowIsAFaultThoughNobodyUsesThem()
    {
        Expression<Func<int, int, int>> first = (taken, _) => taken;
        var one = new Runner("a", 5);
        var observed = new ExpressionObserver().Observe(Invoking<int>(first, minutes, Expression.Divide(Expression.Constant(10), minutes)), one);
        Assert.AreEqual(5, observed.Evaluation.Result);
        one.Minutes = 0;
        Assert.IsInstanceOfType<DivideByZeroException>(observed.Evaluation.Fault);
        one.Minutes = 2;
        Assert.AreEqual((2, null), (observed.Evaluation.Result, observed.Evaluation.Fault));
    }

    [TestMethod]
    public void AndWhatTheyMakeIsOneObject()
    {
        Expression<Func<Wrapper<int>, string?, (Wrapper<int>, Wrapper<int>, string?)>> twice = (made, name) => new(made, made, name);
        Expression<Func<Runner, Wrapper<int>>> make = one => new Wrapper<int>(one.Minutes);
        var one = new Runner("a", 5);
        var observed = new ExpressionObserver().Observe(Invoking<(Wrapper<int>, Wrapper<int>, string?)>(twice, Expression.Invoke(make, runner), Expression.Property(runner, nameof(Runner.Name))), one);
        var (made, again, _) = observed.Evaluation.Result;
        Assert.AreSame(made, again);
        one.Name = "b";
        Assert.AreEqual("b", observed.Evaluation.Result.Item3);
        Assert.AreSame(made, observed.Evaluation.Result.Item1);
        Assert.IsFalse(made.IsDisposed);
        one.Minutes = 6;
        Assert.IsTrue(made.IsDisposed);
        Assert.AreEqual(6, observed.Evaluation.Result.Item2.Value);
        made = observed.Evaluation.Result.Item1;
        observed.Dispose();
        Assert.IsTrue(made.IsDisposed);
    }

    [TestMethod]
    public void AlsoWhereALambdaInsideCapturesThem()
    {
        var runners = new ObservableRangeCollection<Runner>([new("a", 5), new("b", 7), new("c", 9)]);
        var all = Race.Observe(runners);
        Expression<Func<int, int>> slower = limit => all.ObserveCount(other => other.Minutes > limit).Evaluation.Result;
        var one = new Runner("one", 6);
        var observed = new ExpressionObserver().Observe(Invoking<int>(slower, minutes), one);
        Assert.AreEqual(2, observed.Evaluation.Result);
        Assert.AreEqual(1, CountAsked(one, () => one.Minutes = 8));
        Assert.AreEqual(1, observed.Evaluation.Result);
        runners.Add(new("d", 10));
        Assert.AreEqual(2, observed.Evaluation.Result);
        runners[0].Minutes = 11;
        Assert.AreEqual(3, observed.Evaluation.Result);
    }

    [TestMethod]
    public void AndTheObjectsTheyAreAreFollowed()
    {
        Expression<Func<Runner, Runner?, Runner?, int>> sum = (one, itsFriend, theirs) => one.Minutes + itsFriend!.Minutes + theirs!.Minutes;
        var captain = new Runner("captain", 0) { Friend = new("captain's", 1000) };
        var runners = new ObservableRangeCollection<Runner>([new("a", 1) { Friend = new("a's", 100) }, new("b", 2) { Friend = new("b's", 200) }]);
        var sums = Race.Observe(runners).ObserveSelect(Invoking<int>(sum, runner, friend, Expression.Property(Expression.Constant(captain), nameof(Runner.Friend))));
        Assert.AreEqual("1101, 1202", string.Join(", ", sums));
        runners[0].Friend!.Minutes = 300;
        Assert.AreEqual("1301, 1202", string.Join(", ", sums));
        runners[0].Minutes = 3;
        captain.Friend.Minutes = 2000;
        Assert.AreEqual("2303, 2202", string.Join(", ", sums));
        var (left, captains) = (runners[1].Friend!, captain.Friend);
        runners[1].Friend = new("another", 400);
        captain.Friend = new("another", 0);
        Assert.AreEqual("303, 402", string.Join(", ", sums));
        Assert.IsFalse(left.IsHeard || captains.IsHeard);
        runners[1].Friend!.Minutes = 500;
        captain.Friend.Minutes = 4000;
        Assert.AreEqual("4303, 4502", string.Join(", ", sums));
    }

    [TestMethod]
    public void AndNoneIsTakenForAnother()
    {
        Expression<Func<int, int, int>> first = (one, _) => one;
        Expression<Func<int, int, int>> second = (_, other) => other;
        var other = Expression.Negate(minutes);
        var observer = new ExpressionObserver();
        var one = new Runner("a", 5);
        var results = new[] { Invoking<int>(first, minutes, other), Invoking<int>(first, other, minutes), Invoking<int>(second, minutes, other), Invoking<int>(second, other, minutes) }.Select(expression => observer.Observe(expression, one).Evaluation.Result);
        Assert.AreEqual("5, -5, -5, 5", string.Join(", ", results));
        Expression And(int more) =>
            Expression.Add(minutes, Expression.Constant(more));
        static Expression Ignoring(Expression body, params Expression[] arguments) =>
            Expression.Invoke(Expression.Lambda(body, arguments.Select(argument => Expression.Parameter(argument.Type))), arguments);
        results = new[] { Expression.Add(Ignoring(Ignoring(And(20), And(0)), And(0), And(10)), Ignoring(And(30), And(0))), Expression.Add(Ignoring(And(10), And(0)), Ignoring(Ignoring(And(30), And(0)), And(0), And(20))) }.Select(sum => observer.Observe(Expression.Lambda<Func<Runner, int>>(sum, runner), one).Evaluation.Result);
        Assert.AreEqual("60, 50", string.Join(", ", results));
    }

    [TestMethod]
    public void AlsoWhereTheSameLambdaIsInvokedTwice()
    {
        Expression<Func<Runner?, int>> time = taken => taken!.Minutes;
        var one = new Runner("a", 1) { Friend = new("b", 10) };
        var captain = new Runner("captain", 0) { Friend = new("c", 100) };
        var observed = new ExpressionObserver().Observe(Expression.Lambda<Func<Runner, int>>(Expression.Add(Expression.Invoke(time, friend), Expression.Invoke(time, Expression.Property(Expression.Constant(captain), nameof(Runner.Friend)))), runner), one);
        Assert.AreEqual(110, observed.Evaluation.Result);
        one.Friend!.Minutes = 20;
        Assert.AreEqual(120, observed.Evaluation.Result);
        captain.Friend.Minutes = 200;
        Assert.AreEqual(220, observed.Evaluation.Result);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndWhatIsMadeOfWhatWasCapturedIsStillMadeForEachElement()
    {
        Expression<Func<int, Wrapper<int>>> make = taken => new Wrapper<int>(taken);
        var captain = new Runner("captain", 5);
        var made = Race.Observe(new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2)])).ObserveSelect(Invoking<Wrapper<int>>(make, Expression.Property(Expression.Constant(captain), nameof(Runner.Minutes))));
        Assert.AreNotSame(made[0], made[1]);
        captain.Minutes = 6;
        Assert.AreNotSame(made[0], made[1]);
        Assert.AreEqual("6 6", $"{made[0].Value} {made[1].Value}");
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndEachElementHasItsOwnOfWhatDependsOnIt()
    {
        var captain = new Runner("captain", 5);
        var captains = Expression.Property(Expression.Constant(captain), nameof(Runner.Minutes));
        var all = Race.Observe(new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2)]));
        Expression<Func<int, int>> same = taken => taken;
        Expression<Func<int, int, Wrapper<int>>> makeOfSecond = (_, taken) => new Wrapper<int>(taken);
        Expression<Func<Runner, int>> slower = one => all.ObserveCount(other => other.Minutes > one.Minutes).Evaluation.Result;
        string Made(Expression first, Expression second)
        {
            var made = all.ObserveSelect(Invoking<Wrapper<int>>(makeOfSecond, first, second));
            return $"{made[0].Value} {made[1].Value} {made[0].IsDisposed} {ReferenceEquals(made[0], made[1])}";
        }
        Assert.AreEqual("5 5 False False", Made(minutes, captains));
        Assert.AreEqual("1 2 False False", Made(captains, minutes));
        Assert.AreEqual("6 7 False False", Made(captains, Expression.Add(minutes, Expression.Invoke(same, captains))));
        Assert.AreEqual("1 0 False False", Made(captains, Expression.Invoke(slower, runner)));
    }

    static Runner FirstOf(Runner one, Runner other) =>
        other.Minutes < 0 ? other : one;

    [TestMethod]
    public void AndEachElementIsFollowedThroughWhatDependsOnIt()
    {
        var captain = new Runner("captain", 5);
        var runners = new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2)]);
        var all = Race.Observe(runners).ObserveSelect(one => FirstOf(one, captain).Minutes);
        runners[1].Minutes = 4;
        runners[0].Minutes = 3;
        Assert.AreEqual("3, 4", string.Join(", ", all));
    }

    [TestMethod]
    public void AndAQueryIsMadeForAllOnlyWhereItIsMadeOfNothingOfThem()
    {
        var captains = Expression.Property(Expression.Constant(new Runner("captain", 5)), nameof(Runner.Minutes));
        var all = Race.Observe(new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2)]));
        Expression<Func<int, IObservableCollectionQuery<Runner>>> first = taken => all.ObserveTake(taken);
        var forAll = all.ObserveSelect(Invoking<IObservableCollectionQuery<Runner>>(first, captains));
        var forEach = all.ObserveSelect(Invoking<IObservableCollectionQuery<Runner>>(first, minutes));
        Assert.AreSame(forAll[0], forAll[1]);
        Assert.AreNotSame(forEach[0], forEach[1]);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndAnElementGivenAsItIsIsHeardOnce()
    {
        Expression<Func<Runner, int>> itsMinutes = taken => taken.Minutes;
        var one = new Runner("a", 5);
        using var observed = new ExpressionObserver().Observe(Expression.Lambda<Func<Runner, int>>(Expression.Add(minutes, Expression.Invoke(itsMinutes, runner)), runner), one);
        Assert.AreEqual(2, CountAsked(one, () => one.Minutes = 8));
        Assert.AreEqual(16, observed.Evaluation.Result);
    }

    [TestMethod]
    public void AndALambdaInsideMayHaveAParameterOfItsOwnByTheSameName()
    {
        var all = Race.Observe(new ObservableRangeCollection<Runner>([new("a", 5), new("b", 7), new("c", 9)]));
        Expression<Func<Runner, bool>> isSlow = taken => taken.Minutes > 6;
        Expression<Func<IObservableCollectionQuery<Runner>, Expression<Func<Runner, bool>>, int>> count = (query, condition) => query.ObserveCount(condition).Evaluation.Result;
        var evaluation = (MemberExpression)count.Body;
        var call = (MethodCallExpression)((MemberExpression)evaluation.Expression!).Expression!;
        var body = evaluation.Update(((MemberExpression)evaluation.Expression!).Update(call.Update(call.Object is null ? null : Expression.Constant(all), call.Object is null ? [Expression.Constant(all), Expression.Quote(isSlow)] : [Expression.Quote(isSlow)])));
        foreach (var argument in new[] { runner, friend, Expression.Constant(new Runner("another", 0)) })
            Assert.AreEqual(2, new ExpressionObserver().Observe(Invoking<int>(Expression.Lambda(body, isSlow.Parameters), argument), new Runner("one", 0)).Evaluation.Result);
    }
}
