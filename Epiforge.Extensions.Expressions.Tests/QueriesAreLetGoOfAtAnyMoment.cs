namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Each query is disposed of once at each moment in which a change runs the app's code, by the thread which makes the change and by another, also where two observers or a screen meet
/// </summary>
[TestClass]
public class QueriesAreLetGoOfAtAnyMoment
{
    static readonly (string Name, Action<QueriesAreLetGoOfAtAnyMoment> Act)[] changes =
    [
        ("insert", those => those.theirs.Insert(1, those.New(7))),
        ("remove", those => those.theirs.RemoveAt(0)),
        ("replace", those => those.theirs[2] = those.New(9)),
        ("move", those => those.theirs.Move(0, 3)),
        ("the element's own", those => those.theirs[1].Minutes += 4),
        ("a friend's", those => those.theirs[1].Friend!.Minutes += 4),
        ("clear", those => those.theirs.Clear())
    ];

    static readonly (string Name, Func<QueriesAreLetGoOfAtAnyMoment, IObservableCollectionQuery<Runner>, IObservableQuery> Make)[] queries =
    [
        ("slice", (those, all) => all.ObserveSlice(..)),
        ("filter", (those, all) => all.ObserveWhere(runner => those.Seen(runner).Friend!.Minutes > those.captain.Minutes)),
        ("projection of its own", (those, all) => all.ObserveSelect(runner => those.PrizeFor(runner.Minutes))),
        ("projection", (those, all) => all.ObserveSelect(runner => those.PrizeFor(those.Seen(runner).Friend!.Minutes))),
        ("ordering", (those, all) => all.ObserveOrderBy(runner => those.Seen(runner).Friend!.Minutes)),
        ("groupings", (those, all) => all.ObserveGroupBy(runner => those.Seen(runner).Friend!.Minutes % 3)),
        ("lookup", (those, all) => all.ObserveToLookup(runner => those.Seen(runner).Friend!.Minutes % 3)),
        ("distinct", (those, all) => all.ObserveDistinct()),
        ("take", (those, all) => all.ObserveTake(5)),
        ("sum", (those, all) => all.ObserveSum(runner => those.Seen(runner).Friend!.Minutes)),
        ("greatest", (those, all) => all.ObserveMax(runner => those.Seen(runner).Friend!.Minutes)),
        ("count", (those, all) => all.ObserveCount(runner => those.Seen(runner).Friend!.Minutes > 3)),
        ("sequences", (those, all) => all.ObserveSelectMany(runner => new[] { those.Seen(runner).Friend!.Minutes, 1 })),
        ("single changes", (those, all) => all.ObserveIndividualChanges())
    ];

    readonly CollectionObserver another = new();
    readonly Runner captain = new("captain", 4);
    readonly List<Runner> everybody = [];
    readonly List<string> faults = [];
    readonly List<IDisposable> made = [];
    readonly ObservableCollection<Runner> mine = [];
    readonly CollectionObserver observer = new();
    readonly List<Prize> prizes = [];
    readonly Screen screen = new();
    readonly ObservableCollection<Runner> theirs = [];
    Action? act;
    IObservableCollectionQuery<Runner>? beside;

    sealed class Prize :
        IDisposable
    {
        internal int TimesDisposedOf;

        public void Dispose() =>
            Interlocked.Increment(ref TimesDisposedOf);
    }

    sealed class Squad(IObservableCollectionQuery<Runner> members)
    {
        public IObservableCollectionQuery<Runner> Members { get; } = members;
    }

    [return: DisposeWhenDiscarded]
    IDisposable PrizeFor(int minutes)
    {
        act?.Invoke();
        var prize = new Prize();
        prizes.Add(prize);
        return minutes < 100 ? prize : throw new InvalidOperationException();
    }

    Runner Seen(Runner runner)
    {
        act?.Invoke();
        return runner;
    }

    Runner New(int minutes)
    {
        var runner = new Runner("runner", minutes) { Friend = new("friend", minutes) };
        everybody.Add(runner);
        everybody.Add(runner.Friend!);
        return runner;
    }

    T Kept<T>(T one)
        where T : IDisposable
    {
        made.Insert(0, one);
        return one;
    }

    void Note(Action act, string what)
    {
        try
        {
            act();
        }
        catch (Exception ex)
        {
            lock (faults)
                faults.Add($"{what}: {ex.GetType().Name}");
        }
    }

    void Elsewhere(Action act)
    {
        var thread = new Thread(() => Note(act, "disposing")) { IsBackground = true };
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(10)))
            faults.Add("disposing waits");
    }

    IObservableCollectionQuery<Runner> All(string over)
    {
        for (var i = 0; i < 4; ++i)
        {
            mine.Add(New(i));
            theirs.Add(New(i + 3));
        }
        foreach (var one in new[] { observer, another })
            one.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                lock (faults)
                    faults.Add($"told: {e.Exception.GetType().Name}");
            };
        var first = Kept(observer.ObserveReadOnlyList(mine));
        var second = Kept((over.Contains("two observers") ? another : observer).ObserveReadOnlyList(theirs));
        if (over.Contains("copy"))
            second = Kept(second.ObserveUsingSynchronizationContextEventually(screen));
        beside = second;
        return over.StartsWith("list") ? second
            : over.StartsWith("concat") ? Kept(first.ObserveConcat(second))
            : Kept(Kept(observer.ObserveReadOnlyList(new List<Squad> { new(first), new(second) })).ObserveSelectMany(squad => squad.Members));
    }

    /// <summary>
    /// Disposes of the query at the moment of that number, and yields what went wrong, or <c>null</c> if there are not so many
    /// </summary>
    List<string>? Try(string over, Func<QueriesAreLetGoOfAtAnyMoment, IObservableCollectionQuery<Runner>, IObservableQuery> make, Action<QueriesAreLetGoOfAtAnyMoment> change, int at, bool isElsewhere)
    {
        var query = make(this, All(over));
        if (over.Contains("beside"))
            Kept(beside!.ObserveWhere(runner => runner.Minutes > 4));
        var isDone = false;
        void Step()
        {
            if (isDone || at-- > 0)
                return;
            isDone = true;
            if (isElsewhere)
                Elsewhere(query.Dispose);
            else
                query.Dispose();
        }
        query.PropertyChanging += (_, _) => Step();
        query.PropertyChanged += (_, _) => Step();
        if (query is INotifyCollectionChanged collection)
            collection.CollectionChanged += (_, _) => Step();
        if (isElsewhere)
            act = Step;
        Note(() => change(this), "changing");
        Note(screen.Go, "the screen");
        act = null;
        if (!isDone)
            return null;
        Note(() => theirs.Add(New(1)), "changing again");
        Note(screen.Go, "the screen again");
        foreach (var one in made)
            Note(one.Dispose, "disposing of all");
        Note(screen.Go, "the screen at last");
        if (everybody.Exists(runner => runner.IsHeard) || captain.IsHeard)
            faults.Add("a handler is left");
        if (prizes.Exists(prize => prize.TimesDisposedOf != 1))
            faults.Add("an object isn't disposed of once");
        if (observer.QueriesHeld + another.QueriesHeld != 0)
            faults.Add("a query is held");
        return faults;
    }

    [TestMethod]
    [DataRow("list", false)]
    [DataRow("list", true)]
    [DataRow("concat of one observer", false)]
    [DataRow("concat of one observer", true)]
    [DataRow("concat of two observers", false)]
    [DataRow("concat of two observers", true)]
    [DataRow("concat of two observers, beside a filter", false)]
    [DataRow("concat of two observers, beside a filter", true)]
    [DataRow("concat of a list and a copy", false)]
    [DataRow("concat of a list and a copy", true)]
    [DataRow("sequences of one observer", false)]
    [DataRow("sequences of one observer", true)]
    [DataRow("sequences of two observers", false)]
    [DataRow("sequences of two observers", true)]
    [DataRow("sequences of a list and a copy", false)]
    [DataRow("sequences of a list and a copy", true)]
    public void AndNothingThrowsAndNothingIsLeft(string over, bool isElsewhere)
    {
        var wrongs = new List<string>();
        var moments = 0;
        foreach (var (name, make) in queries)
            foreach (var (what, change) in changes)
                for (var at = 0; new QueriesAreLetGoOfAtAnyMoment().Try(over, make, change, at, isElsewhere) is { } faults; ++at)
                {
                    ++moments;
                    if (faults.Count > 0)
                        wrongs.Add($"{name}, {what}, {at}: {string.Join(", ", faults.Distinct())}");
                }
        Assert.IsGreaterThan(50, moments);
        Assert.IsEmpty(wrongs, $"{wrongs.Count} of {moments}; {string.Join(Environment.NewLine, wrongs.Take(3))}");
    }

    /// <summary>
    /// An expression waits for the last step of a change before it is read again, which is another moment than that of the change
    /// </summary>
    [TestMethod]
    public void AlsoAnExpressionOverWhatChangesInSteps()
    {
        var numbers = new ObservableCollection<int> { 1, 2, 3 };
        using var all = observer.ObserveReadOnlyList(numbers);
        using var two = all.ObserveTake(2);
        var isOn = false;
        int Asked(int number)
        {
            act?.Invoke();
            return number;
        }
        Func<int, int> asked = Asked;
        var seen = new ExpressionObserver().Observe(() => asked(two[0]) + captain.Minutes);
        act = () =>
        {
            if (!isOn)
                return;
            isOn = false;
            Elsewhere(seen.Dispose);
        };
        isOn = true;
        numbers.Insert(0, 9);
        Assert.IsFalse(isOn);
        Assert.IsEmpty(faults);
        Assert.IsFalse(captain.IsHeard);
    }

    sealed class Screen :
        SynchronizationContext
    {
        readonly Queue<Action> posted = [];

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Enqueue(() => d(state));

        internal void Go()
        {
            while (posted.TryDequeue(out var act))
                act();
        }
    }
}
