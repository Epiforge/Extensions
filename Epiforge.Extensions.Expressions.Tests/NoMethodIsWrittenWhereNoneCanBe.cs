namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Where an app is compiled ahead of time by Mono, as for iOS under .NET 10, a method written at run time can't be run, not even a small one which leads to an interpreter
/// </summary>
[TestClass]
public class NoMethodIsWrittenWhereNoneCanBe
{
    [ThreadStatic]
    static int looks;

    [ThreadStatic]
    static HashSet<string>? written;

    /// <summary>
    /// Yields what it is given, and notes each method on the way here which no type declares, since it was written at run time
    /// </summary>
    static T Look<T>(T value)
    {
        ++looks;
        foreach (var frame in new StackTrace().GetFrames())
            if (frame.GetMethod() is { DeclaringType: null, Name: var name })
                written?.Add(name);
        return value;
    }

    static string WrittenBy(Action observe)
    {
        (looks, written) = (0, []);
        observe();
        return looks < 2 ? "never got there again" : string.Join(", ", written);
    }

    [TestMethod]
    public void ForALambdaOfAnyKind()
    {
        if (RuntimeFeature.IsDynamicCodeSupported)
            return;
        var (one, two) = (new Runner("one", 1), new Runner("two", 2));
        var runners = new ObservableCollection<Runner> { one, two };
        var limit = new Runner("limit", 0);
        var observer = new ExpressionObserver();
        var list = new CollectionObserver().ObserveReadOnlyList(runners);
        var red = new Dictionary<string, string>();
        void Try(string name, Func<IDisposable> observe)
        {
            if (WrittenBy(() => { using var observed = observe(); one.Minutes += 2; limit.Minutes += 1; runners.Add(new("three", 3)); runners.RemoveAt(2); }) is { Length: > 0 } those)
                red.Add(name, those);
        }
        Try("an expression", () => observer.Observe(runner => Look(runner.Minutes), one));
        Try("of nothing", () => observer.Observe(() => Look(limit.Minutes)));
        Try("of three", () => observer.Observe((x, y, by) => Look(x.Minutes + y.Minutes) * by, one, two, 10));
        Try("where", () => list.ObserveWhere(runner => Look(runner.Minutes) > 1));
        Try("where, with a captured one", () => list.ObserveWhere(runner => Look(runner.Minutes) > limit.Minutes));
        Try("select a number", () => list.ObserveSelect(runner => Look(runner.Minutes)));
        Try("select a text", () => list.ObserveSelect(runner => Look(runner.Name)));
        Try("select a structure", () => list.ObserveSelect(runner => new KeyValuePair<int, string?>(Look(runner.Minutes), runner.Name)));
        Try("order", () => list.ObserveOrderBy(runner => Look(runner.Minutes)));
        Try("group", () => list.ObserveGroupBy(runner => Look(runner.Minutes)));
        Try("sum", () => list.ObserveSum(runner => Look(runner.Minutes)));
        Try("average", () => list.ObserveAverage(runner => Look(runner.Minutes)));
        Try("max", () => list.ObserveMax(runner => Look(runner.Minutes)));
        Try("a dictionary", () => list.ObserveToDictionary(runner => Look(runner.Name!), runner => runner.Minutes));
        Try("a query in a lambda", () => observer.Observe(those => Look(those.ObserveWhere(runner => runner.Minutes > 1).ObserveCount().Evaluation.Result), list));
        Assert.AreEqual("", string.Join("; ", red.Select(pair => $"{pair.Key}: {pair.Value}")));
    }
}
