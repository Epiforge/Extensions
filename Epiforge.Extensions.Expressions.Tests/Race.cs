namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Runners, those who took less than an hour, and those again from the fastest to the slowest
/// </summary>
sealed class Race
{
    public Race(params int[] minutes)
    {
        Runners = new(minutes.Select((minutes, i) => new Runner($"runner {i}", minutes)));
        All = Observe(Runners);
#if !RELEASED_EXPRESSIONS
        All.CollectionObserver.UnhandledException += (_, e) =>
        {
            Reports.Add(e.Exception);
            e.Handled = true;
        };
#endif
        Fast = All.ObserveWhere(runner => runner.Minutes < 60);
        Ranked = Fast.ObserveOrderBy(runner => runner.Minutes);
        followers = [new(Fast), new(Ranked)];
    }

    readonly Follower<Runner>[] followers;

    public IObservableCollectionQuery<Runner> All { get; }

    public IObservableCollectionQuery<Runner> Fast { get; }

    public IObservableCollectionQuery<Runner> Ranked { get; }

    /// <summary>
    /// What was thrown and reported so far
    /// </summary>
    public List<Exception> Reports { get; } = [];

    public int Resets =>
        followers.Sum(follower => follower.Resets);

    public ObservableRangeCollection<Runner> Runners { get; }

    /// <summary>
    /// Asserts that both queries hold what LINQ yields, and that whoever followed what they announced holds the same, and that nothing was reported
    /// </summary>
    public void AssertIsRight(string? after = null)
    {
        CollectionAssert.AreEqual(Runners.Where(runner => runner.Minutes < 60).ToList(), Fast.ToList(), $"fast, {after}");
        CollectionAssert.AreEqual(Fast.OrderBy(runner => runner.Minutes).ToList(), Ranked.ToList(), $"ranked, {after}");
        CollectionAssert.AreEqual(Fast.ToList(), followers[0].Copy, $"who followed fast, {after}");
        CollectionAssert.AreEqual(Ranked.ToList(), followers[1].Copy, $"who followed ranked, {after}");
        Assert.AreEqual(0, Reports.Count, $"{Reports.FirstOrDefault()}, {after}");
    }

    public static IObservableCollectionQuery<T> Observe<T>(IReadOnlyList<T> list) =>
#if RELEASED_EXPRESSIONS
        new CollectionObserver(new ExpressionObserver()).ObserveReadOnlyList(list);
#else
        new CollectionObserver().ObserveReadOnlyList(list);
#endif
}
