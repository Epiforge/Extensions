namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A thread is interrupted as something of the consumer's which yields a single value waits
/// </summary>
[TestClass]
public class InterruptedScalars
{
    sealed class Waiting
    {
        internal ThreadInterruptedException? Kept { get; set; }
        internal bool IsToWait { get; set; }

        internal int Yield(int value)
        {
            if (Kept is { } kept)
                throw kept;
            if (IsToWait)
            {
                IsToWait = false;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            return value;
        }
    }

    static IObservableScalarQuery<int> Build(string kind, CollectionObserver observer, ObservableCollection<int> source, ObservableDictionary<int, int> pairs, Waiting waiting, List<IDisposable> made)
    {
        T keep<T>(T query)
            where T : IDisposable
        {
            made.Add(query);
            return query;
        }
        Func<int, int> yield = waiting.Yield;
        return keep(kind switch
        {
            "aggregate" => keep(observer.ObserveReadOnlyList(source)).ObserveAggregate(() => 0, (sum, item) => sum + item, waiting.Yield),
            "aggregate of a dictionary" => keep(observer.ObserveReadOnlyDictionary(pairs)).ObserveAggregate(() => 0, (sum, key, value) => sum + value, waiting.Yield),
            "index for a count" => keep(observer.ObserveReadOnlyList(source)).ObserveElementAt(count => waiting.Yield(count - 1)),
            _ => keep(keep(observer.ObserveReadOnlyList(source)).ObserveSum()).ObserveTransform(sum => yield(sum))
        });
    }

    static int Expected(string kind, ObservableCollection<int> source) =>
        kind == "index for a count" ? source[^1] : source.Sum();

    static void Change(ObservableCollection<int> source, ObservableDictionary<int, int> pairs, int item)
    {
        source.Add(item);
        pairs.Add(item, item);
    }

    static CollectionObserver Observer(List<Exception> reports)
    {
        var observer = ElementObservation.Observer(true);
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception);
            e.Handled = true;
        };
        return observer;
    }

    /// <summary>
    /// As the query follows a change: it holds the value the change leaves, rather than the interrupt as its fault, and the thread meets the interrupt once
    /// </summary>
    [TestMethod]
    [DataRow("aggregate")]
    [DataRow("aggregate of a dictionary")]
    [DataRow("index for a count")]
    [DataRow("transform")]
    public void AnInterruptForAChangeIsNoFaultOfTheQuery(string kind)
    {
        var reports = new List<Exception>();
        var made = new List<IDisposable>();
        var source = new ObservableCollection<int>([1, 2, 3]);
        var pairs = new ObservableDictionary<int, int> { [1] = 1, [2] = 2, [3] = 3 };
        var waiting = new Waiting();
        var query = Build(kind, Observer(reports), source, pairs, waiting, made);
        waiting.IsToWait = true;
        var (threw, met) = InterruptedPlays.OnAThread(() => Change(source, pairs, 4));
        Assert.IsNull(threw);
        Assert.IsTrue(met);
        Assert.AreEqual((null, Expected(kind, source)), query.Evaluation);
        Change(source, pairs, 5);
        Assert.AreEqual((null, Expected(kind, source)), query.Evaluation);
        Assert.AreEqual(0, reports.Count);
        made.Reverse();
        made.ForEach(each => each.Dispose());
    }

    /// <summary>
    /// As the query is built: the thread meets the interrupt once, and the query built next is right
    /// </summary>
    [TestMethod]
    [DataRow("aggregate")]
    [DataRow("aggregate of a dictionary")]
    [DataRow("index for a count")]
    [DataRow("transform")]
    public void AnInterruptForABuildIsNoFaultOfTheQuery(string kind)
    {
        var reports = new List<Exception>();
        var made = new List<IDisposable>();
        var source = new ObservableCollection<int>([1, 2, 3]);
        var pairs = new ObservableDictionary<int, int> { [1] = 1, [2] = 2, [3] = 3 };
        var waiting = new Waiting { IsToWait = true };
        var observer = Observer(reports);
        var (threw, met) = InterruptedPlays.OnAThread(() => Build(kind, observer, source, pairs, waiting, made));
        Assert.AreNotEqual(threw is ThreadInterruptedException, met);
        var query = Build(kind, observer, source, pairs, waiting, made);
        Assert.AreEqual((null, Expected(kind, source)), query.Evaluation);
        Assert.AreEqual(0, reports.Count);
        made.Reverse();
        made.ForEach(each => each.Dispose());
    }

    /// <summary>
    /// An interrupt which was kept and is thrown for every evaluation is the query's fault once it has been met
    /// </summary>
    [TestMethod]
    [DataRow("aggregate")]
    [DataRow("aggregate of a dictionary")]
    [DataRow("index for a count")]
    [DataRow("transform")]
    public void AnInterruptThrownForEveryEvaluationIsTheFaultOfTheQuery(string kind)
    {
        var made = new List<IDisposable>();
        var source = new ObservableCollection<int>([1, 2, 3]);
        var pairs = new ObservableDictionary<int, int> { [1] = 1, [2] = 2, [3] = 3 };
        var waiting = new Waiting();
        var query = Build(kind, Observer([]), source, pairs, waiting, made);
        waiting.Kept = new();
        InterruptedPlays.OnAThread(() => Change(source, pairs, 4));
        Change(source, pairs, 5);
        Assert.AreSame(waiting.Kept, query.Evaluation.Fault);
        waiting.Kept = null;
        Change(source, pairs, 6);
        Assert.AreEqual((null, Expected(kind, source)), query.Evaluation);
        made.Reverse();
        made.ForEach(each => each.Dispose());
    }
}
