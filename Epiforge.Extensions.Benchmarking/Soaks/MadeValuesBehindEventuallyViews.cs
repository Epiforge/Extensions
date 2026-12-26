namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class MadeValuesBehindEventuallyViews
{
    /// <summary>
    /// Random changes on two threads while a third applies them to the view and reads it: nothing it shows is ever disposed of, it ends holding what its source does, and once all are let go of each value made has been disposed of exactly once
    /// </summary>
    [Soak]
    [DataRow("graph", "context")]
    [DataRow("graph", "callback")]
    [DataRow("apart", "context")]
    [DataRow("apart", "callback")]
    [DataRow("direct", "context")]
    [DataRow("direct", "callback")]
    public void AViewShowsNoDisposedValueUnderChangesOnSeveralThreads(string mode, string kind)
    {
        for (var seed = 1; seed <= 4; ++seed)
        {
            var reports = new ConcurrentQueue<string>();
            var all = new ConcurrentQueue<Made>();
            Item[] pool = [.. Enumerable.Range(0, 6).Select(number => new Item(((char)('a' + number)).ToString()))];
            var items = new ObservableRangeCollection<Item>(pool.Take(3));
            var gate = new Gate();
            var isOver = false;
            using (var source = Observer(mode, reports).ObserveReadOnlyList(items))
            using (var made = source.ObserveSelect(item => ValueTuple.Create(Made.Of(all, item.Name + item.Rank), item.Name)))
            using (var view = View(made, kind, gate))
            {
                Thread Running(Action<Random> act, int number)
                {
                    var random = new Random(seed * 10 + number);
                    var thread = new Thread(() =>
                    {
                        try
                        {
                            while (!Volatile.Read(ref isOver))
                                act(random);
                        }
                        catch (Exception ex)
                        {
                            reports.Enqueue(ex.ToString());
                        }
                    })
                    {
                        IsBackground = true
                    };
                    thread.Start();
                    return thread;
                }
                Thread[] threads =
                [
                    Running(random =>
                    {
                        var item = pool[random.Next(pool.Length)];
                        switch (random.Next(6))
                        {
                            case 0:
                            case 1:
                                if (items.Count < 8)
                                    items.Insert(random.Next(items.Count + 1), item);
                                break;
                            case 2:
                                items.Remove(item);
                                break;
                            case 3:
                                if (items.Count > 0)
                                    items[random.Next(items.Count)] = item;
                                break;
                            case 4:
                                if (items.Count > 1)
                                    items.Move(0, items.Count - 1);
                                break;
                            default:
                                items.Reset(pool.Where(_ => random.Next(2) == 0).ToList());
                                break;
                        }
                    }, 0),
                    Running(random => ++pool[random.Next(pool.Length)].Rank, 1),
                    Running(random =>
                    {
                        gate.Pump();
                        lock (gate)
                            if (view.Any(pair => pair.Item1.Disposals != 0))
                                reports.Enqueue("the view shows a disposed value");
                    }, 2)
                ];
                Thread.Sleep(250);
                Volatile.Write(ref isOver, true);
                foreach (var thread in threads)
                    Assert.IsTrue(thread.Join(bound), "a thread never ended");
                gate.Open();
                Until(() =>
                {
                    lock (gate)
                        return view.SequenceEqual(made);
                }, "the view never came to hold what its source does");
                Assert.IsTrue(reports.IsEmpty, $"seed {seed}: {reports.FirstOrDefault()}");
            }
            lock (gate)
                Assert.AreEqual(string.Empty, Unsettled(all), $"seed {seed}");
        }
    }
}
