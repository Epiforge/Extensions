namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The first read of anything after a thread was interrupted as it took a change finds what the change left, though the thread was interrupted in the work of another observer, which what is read reads directly or through yet others
/// </summary>
[TestClass]
public class OwedWorkDoneAcrossObservers
{
    sealed class Made(int rank) :
        IDisposable
    {
        internal int Disposals;

        public int Rank { get; } = rank;

        public void Dispose() =>
            ++Disposals;
    }

    sealed class Item(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        internal bool Interrupts { get; set; }

        public int Rank
        {
            get
            {
                if (Interrupts)
                {
                    Interrupts = false;
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(Timeout.Infinite);
                }
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly Dictionary<string, Func<CollectionObserver, IObservableCollectionQuery<int>, Func<string>>> readers = new()
    {
        ["concat, first"] = (observer, source) => Reading(observer.ObserveReadOnlyList(source).ObserveConcat(observer.ObserveReadOnlyList(Array.Empty<int>()))),
        ["concat, second"] = (observer, source) => Reading(observer.ObserveReadOnlyList(Array.Empty<int>()).ObserveConcat(source)),
        ["dictionary"] = (observer, source) => observer.ObserveReadOnlyList(source).ObserveToDictionary(item => item, item => item) is var dictionary ? () => Show(dictionary.Keys.OrderBy(key => key)) : null!,
        ["group by"] = (observer, source) => observer.ObserveReadOnlyList(source).ObserveGroupBy(item => item) is var groupings ? () => Show(groupings.Where(grouping => grouping.Count > 0).Select(grouping => grouping.Key).OrderBy(key => key)) : null!,
        ["list"] = (observer, source) => Reading(observer.ObserveReadOnlyList(source)),
        ["observation"] = (observer, source) => observer.ExpressionObserver.Observe(() => source.Sum()) is var observation ? () => $"{observation.Evaluation.Result}" : null!,
        ["observation, untyped"] = (observer, source) => observer.ExpressionObserver.Observe(() => source.Sum()) is var observation ? () => $"{((IObservableExpression)observation).Evaluation.Result}" : null!,
        ["observation of it"] = (observer, source) => observer.ExpressionObserver.Observe(items => items.Sum(), source) is var observation ? () => $"{observation.Evaluation.Result}" : null!,
        ["observation of it, untyped"] = (observer, source) => observer.ExpressionObserver.Observe(items => items.Sum(), source) is var observation ? () => $"{((IObservableExpression)observation).Evaluation.Result}" : null!,
        ["order by"] = (observer, source) => Reading(observer.ObserveReadOnlyList(source).ObserveOrderBy(item => item)),
        ["select many"] = (observer, source) => Reading(observer.ObserveReadOnlyList(new[] { source }).ObserveSelectMany(item => item)),
        ["sum"] = (observer, source) => observer.ObserveReadOnlyList(source).ObserveSum() is var sum ? () => $"{sum.Evaluation.Result}" : null!,
        ["where"] = (observer, source) => Reading(observer.ObserveReadOnlyList(source).ObserveWhere(item => item > 0))
    };

    static Func<string> Reading(IObservableCollectionQuery<int> query) =>
        () => Show(query);

    static string Show(IEnumerable<int> items) =>
        string.Join(",", items);

    static CollectionObserver Observer(string mode)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        return new(new ExpressionObserver(options));
    }

    static void ChangeAndBeInterrupted(Action change)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                change();
                try
                {
                    Thread.Sleep(1);
                }
                catch (ThreadInterruptedException)
                {
                    return;
                }
                Assert.Fail("the thread was not interrupted");
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        Assert.IsTrue(thread.Join(20000));
        Assert.IsNull(thrown, $"{thrown}");
    }

    static IEnumerable<object[]> Rows =>
        from reader in readers.Keys from maker in new[] { "select", "where", "order by" } from mode in new[] { "direct", "accelerated", "graph" } from between in new[] { 0, 1, 2 } select new object[] { reader, maker, mode, between };

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void TheFirstReadFindsWhatAnInterruptedChangeLeft(string reader, string maker, string mode, int between)
    {
        var items = new[] { new Item(1), new Item(2), new Item(3) };
        var source = Observer(mode).ObserveReadOnlyList(items);
        var made = maker switch
        {
            "select" => source.ObserveSelect(item => item.Rank),
            "where" => source.ObserveWhere(item => item.Rank > 1).ObserveSelect(item => item.Rank),
            _ => source.ObserveOrderBy(item => item.Rank).ObserveSelect(item => item.Rank)
        };
        for (var i = 0; i < between; ++i)
            made = Observer(mode).ObserveReadOnlyList(made).ObserveSelect(item => item * 1);
        var read = readers[reader](Observer(mode), made);
        read();
        ChangeAndBeInterrupted(() =>
        {
            items[0].Interrupts = true;
            items[0].Rank = 5;
        });
        var first = read();
        var left = (maker == "order by" ? new[] { 2, 3, 5 } : [5, 2, 3]).ToArray();
        Assert.AreEqual(reader switch
        {
            "dictionary" or "group by" or "order by" => "2,3,5",
            "observation" or "observation, untyped" or "observation of it" or "observation of it, untyped" or "sum" => "10",
            _ => Show(left)
        }, first);
    }

    /// <summary>
    /// The thread is interrupted in the second of three observers as the first disposes of the value that one held; what is read through the third is not that value
    /// </summary>
    [TestMethod]
    [DataRow("direct")]
    [DataRow("accelerated")]
    public void NothingReadThroughAThirdObserverIsDisposedOf(string mode)
    {
        var item = new Item(1);
        var slow = new Item(7);
        var made = Observer(mode).ObserveReadOnlyList(new[] { item }).ObserveSelect(each => new Made(each.Rank));
        var paired = Observer(mode).ObserveReadOnlyList(new[] { slow }).ObserveSelect(each => new KeyValuePair<Made, int>(made[0], each.Rank));
        var read = Observer(mode).ObserveReadOnlyList(paired).ObserveWhere(pair => pair.Value > 0);
        ChangeAndBeInterrupted(() =>
        {
            slow.Interrupts = true;
            item.Rank = 5;
        });
        var held = read.Single().Key;
        Assert.AreEqual(5, held.Rank);
        Assert.AreEqual(0, held.Disposals);
    }
}
