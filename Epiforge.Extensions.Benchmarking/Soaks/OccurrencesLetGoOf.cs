namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class OccurrencesLetGoOf
{
    /// <summary>
    /// One thread changes a list elements of which occur several times as others build queries over it and let go of them; once all is at rest and every query is let go of, nothing listens to an element or to what the lambdas read beside it, as it would were an observation left undisposed
    /// </summary>
    [Soak]
    [DoNotParallelize]
    [DataRow("Where", "accelerated")]
    [DataRow("Where", "graph")]
    [DataRow("Select", "accelerated")]
    [DataRow("Select", "graph")]
    public void QueriesLetGoOfAsTheyChangeLeaveNoObservation(string kind, string mode)
    {
        var reports = new ConcurrentQueue<string>();
        void reported(ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception}");
        }
        var limit = new Item(2);
        var items = new Item[] { new(8), new(7), new(6) };
        var source = new ObservableRangeCollection<Item>([.. items, .. items]);
        var root = Observer(mode, reported).ObserveReadOnlyList(source);
        IDisposable? announced = null;
        var isEnding = false;
        var joins = Enumerable.Range(0, 2).Select(_ => MadeValuesHeldOutOfSight.Begun(() =>
        {
            while (!Volatile.Read(ref isEnding))
                Interlocked.Exchange(ref announced, null)?.Dispose();
        })).ToArray();
        var random = new Random(17);
        var end = Environment.TickCount64 + 3000;
        while (Environment.TickCount64 < end)
        {
            var query = Over(kind, root, limit);
            ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => Interlocked.CompareExchange(ref announced, query, null);
            switch (random.Next(4))
            {
                case 0:
                    source.RemoveAt(source.Count - 1);
                    break;
                case 1:
                    source[random.Next(source.Count)] = items[random.Next(items.Length)];
                    break;
                case 2:
                    source.Reset([.. items, .. items]);
                    break;
                default:
                    source.Insert(random.Next(source.Count + 1), items[random.Next(items.Length)]);
                    break;
            }
            if (source.Count is < 4 or > 9)
                source.Reset([.. items, .. items]);
            query.Dispose();
        }
        Volatile.Write(ref isEnding, true);
        foreach (var join in joins)
            join();
        announced?.Dispose();
        root.Dispose();
        Assert.AreEqual("", string.Join(Environment.NewLine, reports));
        Assert.AreEqual("0,0,0,0", string.Join(",", items.Append(limit).Select(item => item.Handlers)), "handlers left");
    }
}
