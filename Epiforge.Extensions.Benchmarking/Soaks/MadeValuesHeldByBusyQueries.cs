namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class MadeValuesHeldByBusyQueries
{
    [Soak]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AQueryReadByAnotherChangedByManyThreadsHoldsNothingDisposedOf(string kind)
    {
        const int writers = 4;
        const int changes = 400;
        var world = new World();
        var observer = Observer();
        var parts = Enumerable.Range(0, 6).Select(i => new Part(world, $"p{i}", i)).ToArray();
        var gate = new Part(world, "gate", 2);
        var source = new ObservableRangeCollection<Part>(parts);
        using var root = observer.ObserveReadOnlyList(source);
        var made = root.ObserveSelect(part => new Made(part));
        var query = Over(kind, made, gate);
        var last = Over("Select", made.ObserveWhere(value => value.Size % 2 == 0), gate);
        foreach (var read in new[] { query, last })
            ((INotifyCollectionChanged)read).CollectionChanged += (_, e) =>
            {
                Use(e.OldItems, "announced as let go of");
                Use(e.NewItems, "announced as taken");
            };
        Run([.. Enumerable.Range(0, writers).Select(number => (Action)(() =>
        {
            var random = new Random(number);
            for (var i = 0; i < changes; ++i)
                if (number == 0 && i % 4 == 0)
                {
                    var at = random.Next(source.Count);
                    var part = source[at];
                    source.RemoveAt(at);
                    source.Insert(random.Next(source.Count + 1), part);
                }
                else if (random.Next(5) == 0)
                    gate.Size = random.Next(6);
                else
                    parts[random.Next(parts.Length)].Size = random.Next(10);
        }))]);
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        ((IDisposable)last).Dispose();
        made.Dispose();
    }
}
