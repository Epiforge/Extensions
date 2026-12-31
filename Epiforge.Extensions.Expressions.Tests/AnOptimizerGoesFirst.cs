namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class AnOptimizerGoesFirst
{
    static IEnumerable<object[]> Ways()
    {
        static object[] way(string name, Func<IObservableCollectionQuery<Runner>, object?> ask, object? expected) =>
            [name, ask, expected!];
        yield return way("select", all => string.Join(' ', all.ObserveSelect(one => one.Minutes + 1)), "11 12");
        yield return way("select many", all => string.Join(' ', all.ObserveSelectMany(one => Enumerable.Repeat(one.Minutes, 1))), "1 1 2 2");
        yield return way("where", all => all.ObserveWhere(one => one.Minutes > 1).Count, 2);
        yield return way("order by", all => all.ObserveOrderBy(one => one.Minutes * 1)[0].Minutes, 2);
        yield return way("order by several", all => all.ObserveOrderBy((one => 1, false), (one => one.Minutes * 1, false))[0].Minutes, 2);
        yield return way("group by", all => all.ObserveGroupBy(one => one.Minutes * 1).First().Key, -1);
        yield return way("sum", all => all.ObserveSum(one => one.Minutes + 1).Evaluation.Result, 23);
        yield return way("average", all => all.ObserveAverage(one => one.Minutes + 1).Evaluation.Result, 11);
        yield return way("max", all => all.ObserveMax(one => one.Minutes * 1).Evaluation.Result, -1);
        yield return way("transform", all => all.ObserveCount().ObserveTransform(count => count + 1).Evaluation.Result, 12);
        yield return way("to dictionary", all => string.Join(' ', all.ObserveToDictionary(one => one.Minutes * 1, one => one.Minutes + 1).Select(pair => $"{pair.Key}:{pair.Value}")), "-1:11 -2:12");
        yield return way("a dictionary's where", all => all.ObserveToDictionary(one => one.Name!, one => one.Minutes).ObserveWhere((name, minutes) => minutes > 1).Count, 2);
        yield return way("a dictionary's select", all => string.Join(' ', all.ObserveToDictionary(one => one.Name!, one => one.Minutes).ObserveSelect((name, minutes) => minutes * 1, (name, minutes) => minutes + 1).Select(pair => $"{pair.Key}:{pair.Value}")), "-1:11 -2:12");
        yield return way("a dictionary to a collection", all => string.Join(' ', all.ObserveToDictionary(one => one.Name!, one => one.Minutes).ObserveToCollection((name, minutes) => minutes + 1)), "11 12");
    }

    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void WhateverAQueryIsGiven(string name, Delegate ask, object? expected)
    {
        var observer = new CollectionObserver(new ExpressionObserverOptions { Optimizer = new Changer().Visit });
        Assert.AreEqual(expected, ((Func<IObservableCollectionQuery<Runner>, object?>)ask)(observer.ObserveReadOnlyList<Runner>([new("b", 1), new("a", 2)])), name);
    }

    [TestMethod]
    public void WhateverIsObservedUnlessThatIsAskedFor()
    {
        var observer = new ExpressionObserver(new() { Optimizer = new Changer().Visit });
        var three = 3;
        LambdaExpression any = (int a) => a + 1;
        Expression<Func<int>> none = () => three + 1;
        Expression<Func<int, int>> one = a => a + 1;
        Expression<Func<int, int, int>> two = (a, b) => a + b + 1;
        Expression<Func<int, int, int, int>> all = (a, b, c) => a + b + c + 1;
        Assert.AreEqual(13, observer.Observe<int>(any, 3).Evaluation.Result);
        Assert.AreEqual(4, observer.ObserveWithoutOptimization<int>(any, 3).Evaluation.Result);
        Assert.AreEqual(13, observer.Observe(none).Evaluation.Result);
        Assert.AreEqual(4, observer.ObserveWithoutOptimization(none).Evaluation.Result);
        Assert.AreEqual(13, observer.Observe(one, 3).Evaluation.Result);
        Assert.AreEqual(4, observer.ObserveWithoutOptimization(one, 3).Evaluation.Result);
        Assert.AreEqual(15, observer.Observe(two, 3, 2).Evaluation.Result);
        Assert.AreEqual(6, observer.ObserveWithoutOptimization(two, 3, 2).Evaluation.Result);
        Assert.AreEqual(16, observer.Observe(all, 3, 2, 1).Evaluation.Result);
        Assert.AreEqual(7, observer.ObserveWithoutOptimization(all, 3, 2, 1).Evaluation.Result);
    }

    [TestMethod]
    public void OnceForEachLambdaAndMayYieldNothing()
    {
        var given = new List<Expression>();
        var observer = new ExpressionObserver(new()
        {
            Optimizer = lambda =>
            {
                given.Add(lambda);
                return null!;
            }
        });
        Expression<Func<int, int>> lambda = a => a + 1;
        Assert.AreEqual((4, 5), (observer.Observe(lambda, 3).Evaluation.Result, observer.Observe(lambda, 4).Evaluation.Result));
        Assert.AreSame(lambda, given.Single());
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void SoThatQueriesItMakesEqualAreShared()
    {
        var evaluations = 0;
        var runner = new Runner("a", 1) { Asked = () => ++evaluations };
        var runners = new ObservableRangeCollection<Runner> { runner };
        Expression<Func<Runner, bool>> same = one => one.Minutes > 0;
        int asked(Func<Expression, Expression>? optimizer)
        {
            var all = new CollectionObserver(new ExpressionObserverOptions { Optimizer = optimizer }).ObserveReadOnlyList(runners);
            evaluations = 0;
            using var first = all.ObserveWhere(one => one.Minutes > 0 && one.Name != "b");
            using var second = all.ObserveWhere(one => one.Minutes > 0 && one.Name != "c");
            return evaluations;
        }
        Assert.AreEqual((2, 1), (asked(null), asked(_ => same)));
    }

    /// <summary>
    /// Makes ten more of what is added to, the opposite of what is multiplied, and less of what is compared
    /// </summary>
    sealed class Changer :
        ExpressionVisitor
    {
        protected override Expression VisitBinary(BinaryExpression node) =>
            node switch
            {
                { NodeType: ExpressionType.Add, Right: ConstantExpression { Value: 1 } } => Expression.Add(Visit(node.Left), Expression.Constant(10)),
                { NodeType: ExpressionType.Multiply } => Expression.Negate(node.Left),
                { NodeType: ExpressionType.GreaterThan } => Expression.GreaterThanOrEqual(node.Left, node.Right),
                _ => base.VisitBinary(node)
            };

        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            node.Method.Name == nameof(Enumerable.Repeat) ? node.Update(null, [node.Arguments[0], Expression.Constant(2)]) : base.VisitMethodCall(node);
    }
}
