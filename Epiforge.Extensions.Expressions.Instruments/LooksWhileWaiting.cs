namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Counts how often a query looks at the lambdas which wait for the last step of a change, while more of them come to wait
/// </summary>
/// <remarks>
/// The library counts nothing itself. This puts a set with a comparer of its own where the query would make one, and says so if that is no longer possible.
/// </remarks>
static class LooksWhileWaiting
{
    const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    sealed class Counting :
        IEqualityComparer<Action>
    {
        public long Looks { get; private set; }

        public bool Equals(Action? x, Action? y)
        {
            ++Looks;
            return x == y;
        }

        public int GetHashCode(Action act)
        {
            ++Looks;
            return act.GetHashCode();
        }
    }

    sealed class Reader(IObservableCollectionQuery<Runner> query)
    {
        public IObservableCollectionQuery<Runner> Query { get; } = query;
    }

    static (long Looks, int Waiting) Count(int lambdas)
    {
        var race = new Race(10, 20, 30, 40);
        using var ordered = race.All.ObserveOrderBy(runner => runner.Minutes);
        using var all = race.All.CollectionObserver.ObserveReadOnlyList(Enumerable.Range(0, lambdas).Select(_ => new Reader(ordered)).ToArray());
        using var readers = all.ObserveWhere(reader => reader.Query.Count > 4);
        var hold = ordered.GetType();
        while (hold.GetProperty("Uncommon", hidden) is null)
            hold = hold.BaseType ?? throw new InvalidOperationException("a hold keeps what waits elsewhere by now");
        var uncommon = hold.GetProperty("Uncommon", hidden)!.GetValue(ordered)!;
        var counting = new Counting();
        var waiting = new HashSet<Action>(counting);
        uncommon.GetType().GetField("WaitingForSteps", hidden)!.SetValue(uncommon, waiting);
        race.Runners.InsertRange(0, [new("a", 5), new("b", 25), new("c", 60)]);
        return readers.Count == lambdas ? (counting.Looks, waiting.Count) : throw new InvalidOperationException("not every lambda was read again");
    }

    public static int Report()
    {
        var isInProportion = true;
        foreach (var lambdas in new[] { 1000, 2000 })
        {
            var (looks, waiting) = Count(lambdas);
            Console.WriteLine($"{lambdas:N0} lambdas: {waiting:N0} waited, {looks:N0} looks");
            isInProportion &= waiting == lambdas && looks <= lambdas * 8L;
        }
        return isInProportion ? 0 : 1;
    }
}
