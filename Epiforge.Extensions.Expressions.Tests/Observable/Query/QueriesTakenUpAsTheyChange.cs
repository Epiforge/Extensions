namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;

/// <summary>
/// A query which takes up another by listening to it and copying it, as one of another observer does, holds what that one does, though it changes as it is taken up or from within a handler of an earlier change
/// </summary>
[TestClass]
[DoNotParallelize]
public class QueriesTakenUpAsTheyChange
{
    static readonly string[] takers = ["enumerable", "generic enumerable", "list", "generic list", "read-only list", "select many"];
    static readonly FieldInfo takingUp = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("TakingUp", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo read = takingUp.DeclaringType!.GetField("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly string[] changes = ["add", "remove", "item"];

    static IObservableCollectionQuery<int> Source(string kind, CollectionObserver observer, IReadOnlyList<Part> first, IReadOnlyList<Part> second) =>
        kind switch
        {
            "select" => observer.ObserveReadOnlyList(first).ObserveSelect(part => part.Size),
            "where" => observer.ObserveReadOnlyList(first).ObserveSelect(part => part.Size).ObserveWhere(size => size > 0),
            "order by" => observer.ObserveReadOnlyList(first).ObserveSelect(part => part.Size).ObserveOrderBy(size => size),
            "concat" => observer.ObserveReadOnlyList(first).ObserveSelect(part => part.Size).ObserveConcat(observer.ObserveReadOnlyList(second).ObserveSelect(part => part.Size)),
            "concat of concats" => Source("concat", observer, first, second).ObserveConcat(Source("select", observer, first, second)),
            _ => Source("concat", observer, first, second).ObserveSkip(1)
        };

    static IObservableCollectionQuery<int> Take(string taker, CollectionObserver observer, IObservableCollectionQuery<int> source) =>
        taker switch
        {
            "enumerable" => observer.ObserveEnumerable((IEnumerable)source).ObserveSelect(item => (int)item!),
            "generic enumerable" => observer.ObserveEnumerable(source),
            "list" => observer.ObserveList((IList)source).ObserveSelect(item => (int)item!),
            "generic list" => observer.ObserveList((IList<int>)source),
            "read-only list" => observer.ObserveReadOnlyList(source),
            _ => observer.ObserveReadOnlyList(new[] { source }).ObserveSelectMany(item => item)
        };

    static CollectionObserver Observer(string mode) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" }));

    static string Show(IEnumerable<int> items) =>
        string.Join(",", items);

    static Part[] Parts(int from, int count)
    {
        var world = new World();
        return Enumerable.Range(from, count).Select(i => new Part(world, $"p{i}", i * 10)).ToArray();
    }

    static void Change(string change, ObservableRangeCollection<Part> parts, int by)
    {
        if (change == "add")
            parts.Insert(0, Parts(by, 1)[0]);
        else if (change == "remove")
            parts.RemoveAt(0);
        else
            parts[1].Size = by;
    }

    static IEnumerable<object[]> TakenUp =>
        from taker in takers from source in new[] { "select", "where", "order by", "concat", "skip" } from change in changes from mode in new[] { "direct", "accelerated" } from isOneObserver in new[] { true, false } select new object[] { taker, source, change, mode, isOneObserver };

    /// <summary>
    /// What is taken up changes between being heard and being copied, or the other way about
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(TakenUp))]
    public void AChangeAsAQueryIsTakenUpIsNotLost(string taker, string kind, string change, string mode, bool isOneObserver)
    {
        var first = new ObservableRangeCollection<Part>(Parts(1, 4));
        var second = new ObservableRangeCollection<Part>(Parts(11, 4));
        var observer = Observer(mode);
        var source = Source(kind, observer, first, second);
        var isChanged = false;
        takingUp.SetValue(null, (Action<object>)(taken =>
        {
            if (isChanged || !ReferenceEquals(taken, source))
                return;
            isChanged = true;
            Change(change, first, 7);
        }));
        IObservableCollectionQuery<int> taking;
        try
        {
            taking = Take(taker, isOneObserver ? observer : Observer(mode), source);
        }
        finally
        {
            takingUp.SetValue(null, null);
        }
        Assert.IsTrue(isChanged);
        Assert.AreEqual(Show(source), Show(taking));
        Change(change, first, 8);
        Assert.AreEqual(Show(source), Show(taking));
    }

    static IEnumerable<object[]> ReadFirst =>
        from taker in takers where taker != "select many" from source in new[] { "collection", "select", "concat", "skip" } from change in changes where source != "collection" || change != "item" from times in new[] { 1, 3 } select new object[] { taker, source, change, times };

    /// <summary>
    /// What is taken up changes just after it was read for the first time, and again after it was read again
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ReadFirst))]
    public void AChangeAsAQueryHasJustBeenReadIsNotLost(string taker, string kind, string change, int times)
    {
        var first = new ObservableRangeCollection<Part>(Parts(1, 6));
        var second = new ObservableRangeCollection<Part>(Parts(11, 4));
        var numbers = new ObservableRangeCollection<int>([10, 20, 30, 40, 50, 60]);
        var observer = Observer("direct");
        var query = Source(kind, observer, first, second);
        var source = kind == "collection" ? (IReadOnlyList<int>)numbers : query;

        void make(int by)
        {
            if (kind != "collection")
                Change(change, first, by);
            else if (change == "add")
                numbers.Insert(0, by);
            else
                numbers.RemoveAt(0);
        }

        var left = times;
        read.SetValue(null, (Action<object>)(_ =>
        {
            if (left > 0)
                make(left--);
        }));
        IObservableCollectionQuery<int> taking;
        try
        {
            var other = Observer("direct");
            taking = source is IObservableCollectionQuery<int> taken ? Take(taker, other, taken) : taker switch
            {
                "enumerable" => other.ObserveEnumerable((IEnumerable)source).ObserveSelect(item => (int)item!),
                "generic enumerable" => other.ObserveEnumerable(source),
                "list" => other.ObserveList((IList)source).ObserveSelect(item => (int)item!),
                "generic list" => other.ObserveList((IList<int>)source),
                _ => other.ObserveReadOnlyList(source)
            };
        }
        finally
        {
            read.SetValue(null, null);
        }
        Assert.AreEqual(0, left);
        Assert.AreEqual(Show(source), Show(taking));
        make(8);
        Assert.AreEqual(Show(source), Show(taking));
    }

    static IEnumerable<object[]> Nested =>
        from taker in takers from source in new[] { "select", "where", "order by", "concat", "concat of concats", "skip" } from change in changes from isOther in new[] { true, false } from isOneObserver in new[] { true, false } select new object[] { taker, source, change, isOther, isOneObserver };

    /// <summary>
    /// A handler which heard of a change first makes another, of the same or of another of the collections the query reads, before the query which took this one up hears of the first
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Nested))]
    public void AChangeMadeByAnEarlierHandlerIsTakenInOrder(string taker, string kind, string change, bool isOther, bool isOneObserver)
    {
        var first = new ObservableRangeCollection<Part>(Parts(1, 4));
        var second = new ObservableRangeCollection<Part>(Parts(11, 4));
        var observer = Observer("direct");
        var source = Source(kind, observer, first, second);
        var isLeft = true;
        ((INotifyCollectionChanged)source).CollectionChanged += (_, _) =>
        {
            if (!isLeft)
                return;
            isLeft = false;
            Change(change, isOther ? second : first, 9);
        };
        var taking = Take(taker, isOneObserver ? observer : Observer("direct"), source);
        var mirror = new List<int>(taking);
        ((INotifyCollectionChanged)taking).CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                mirror.Clear();
                mirror.AddRange(taking);
                return;
            }
            for (var i = 0; i < (e.OldItems?.Count ?? 0); ++i)
                mirror.RemoveAt(e.OldStartingIndex);
            for (var i = 0; i < (e.NewItems?.Count ?? 0); ++i)
                mirror.Insert(e.NewStartingIndex + i, (int)e.NewItems![i]!);
        };
        Change(change, first, 8);
        Assert.IsFalse(isLeft);
        Assert.AreEqual(Show(source), Show(taking));
        Assert.AreEqual(Show(source), Show(mirror));
        Change(change, first, 7);
        Assert.AreEqual(Show(source), Show(taking));
        Assert.AreEqual(Show(source), Show(mirror));
    }

    /// <summary>
    /// A dictionary changes between being heard and being read, or just after it was read for the first time
    /// </summary>
    [TestMethod]
    [DataRow("query", true)]
    [DataRow("query", false)]
    [DataRow("dictionary", true)]
    [DataRow("dictionary", false)]
    public void AChangeAsADictionaryIsTakenUpIsNotLost(string kind, bool isRead)
    {
        var contents = new ObservableDictionary<int, int> { [1] = 1, [2] = 2 };
        var source = kind == "query" ? (IReadOnlyDictionary<int, int>)Observer("direct").ObserveReadOnlyDictionary(contents) : contents;
        var seam = isRead ? read : takingUp;
        var isChanged = false;
        seam.SetValue(null, (Action<object>)(taken =>
        {
            if (isChanged || !ReferenceEquals(taken, source))
                return;
            isChanged = true;
            contents[2] = 3;
            contents[4] = 4;
        }));
        IObservableDictionaryQuery<int, int> taking;
        try
        {
            taking = Observer("direct").ObserveReadOnlyDictionary(source);
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.IsTrue(isChanged);
        Assert.AreEqual("1:1,2:3,4:4", string.Join(",", taking.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}")));
        contents.Remove(1);
        Assert.AreEqual("2:3,4:4", string.Join(",", taking.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}")));
    }

    static IEnumerable<object[]> Raced =>
        from taker in takers from source in new[] { "select", "where", "concat" } from mode in new[] { "direct", "accelerated" } select new object[] { taker, source, mode };

    /// <summary>
    /// Queries of another observer take up a query again and again as another thread changes it
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Raced))]
    public void QueriesTakenUpAsAnotherThreadChangesThemHoldWhatTheyDo(string taker, string kind, string mode)
    {
        const int rounds = 300;
        var first = new ObservableRangeCollection<Part>(Parts(1, 4));
        var second = new ObservableRangeCollection<Part>(Parts(11, 4));
        var source = Source(kind, Observer(mode), first, second);
        var other = Observer(mode);
        using var gate = new Barrier(2);
        Exception? thrown = null;
        var changing = new Thread(() =>
        {
            try
            {
                for (var round = 0; round < rounds; ++round)
                {
                    Assert.IsTrue(gate.SignalAndWait(20000));
                    Thread.SpinWait(round % 60 * 4);
                    Change(round % 3 == 0 ? "add" : round % 3 == 1 ? "remove" : "item", first, round + 1);
                    second[round % 4].Size = round + 1;
                    Assert.IsTrue(gate.SignalAndWait(20000));
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }) { IsBackground = true };
        changing.Start();
        var wrong = new List<string>();
        for (var round = 0; round < rounds; ++round)
        {
            Assert.IsTrue(gate.SignalAndWait(20000), thrown?.ToString());
            using var taking = Take(taker, other, source);
            Assert.IsTrue(gate.SignalAndWait(20000), thrown?.ToString());
            if (Show(source) is var held && Show(taking) is var took && held != took)
                wrong.Add($"round {round}: {took}, not {held}");
        }
        Assert.IsTrue(changing.Join(20000));
        Assert.IsNull(thrown);
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong.Take(5)));
    }
}
