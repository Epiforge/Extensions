namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// One thread disposes of a query while another is in the middle of a change, which a handler holds open until that is done
/// </summary>
[TestClass]
public class QueriesAreLetGoOfElsewhere
{
    readonly CollectionObserver observer = new();
    readonly List<Prize> prizes = [];
    readonly ObservableCollection<Runner> runners = [new("one", 1), new("two", 2)];
    readonly ConcurrentQueue<string> wrongs = [];

    public sealed class Prize :
        IDisposable
    {
        internal List<Thread> DisposedOn { get; } = [];

        public void Dispose() =>
            DisposedOn.Add(Thread.CurrentThread);
    }

    [return: DisposeWhenDiscarded]
    public Prize? PrizeFor(int minutes)
    {
        var prize = new Prize();
        prizes.Add(prize);
        return minutes >= 0 ? prize : null;
    }

    /// <summary>
    /// Has other threads do something, and notes what goes wrong, since a handler has nobody to throw to
    /// </summary>
    void Elsewhere(params Action[] acts)
    {
        var threads = Array.ConvertAll(acts, act => new Thread(() =>
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                wrongs.Enqueue(ex.ToString());
            }
        }));
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            if (!thread.Join(TimeSpan.FromSeconds(10)))
                wrongs.Enqueue("disposing waits for the handler");
        if (prizes.Exists(prize => prize.DisposedOn.Count > 0))
            wrongs.Enqueue("disposed of during the change");
    }

    /// <summary>
    /// Changes a runner, and has other threads do something while the first of all handlers is called
    /// </summary>
    void Meanwhile(IObservableCollectionQuery<Runner> all, params Action[] acts)
    {
        using var first = all.ObserveSelect(one => one.Minutes);
        var isDone = false;
        first.CollectionChanged += (_, _) =>
        {
            if (isDone)
                return;
            isDone = true;
            Elsewhere(acts);
        };
        runners[0].Minutes = 5;
        Assert.IsTrue(isDone);
        Assert.IsEmpty(wrongs, string.Join(Environment.NewLine, wrongs));
    }

    void AssertAllAreGone()
    {
        Assert.IsNotEmpty(prizes);
        foreach (var prize in prizes)
        {
            Assert.HasCount(1, prize.DisposedOn);
            Assert.AreSame(Thread.CurrentThread, prize.DisposedOn[0]);
        }
    }

    [NotByTheGraph("The graph disposes of what a lambda made during the change, whoever lets go of the query meanwhile")]
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void SoTheyGoOnceTheChangeIsOver(int threads)
    {
        using var all = observer.ObserveReadOnlyList(runners);
        var one = all.ObserveSelect(runner => PrizeFor(runner.Minutes));
        Meanwhile(all, [.. Enumerable.Repeat(one.Dispose, threads)]);
        AssertAllAreGone();
        Assert.AreEqual(1, observer.QueriesHeld);
        runners[0].Minutes = 6;
        AssertAllAreGone();
    }

    [NotByTheGraph("The graph disposes of what a lambda made during the change, whoever lets go of the query meanwhile")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AlsoOneBeneathAnother(bool isLowerFirst)
    {
        using var all = observer.ObserveReadOnlyList(runners);
        var lower = all.ObserveSelect(runner => PrizeFor(runner.Minutes));
        var upper = lower.ObserveWhere(prize => prize != null);
        Meanwhile(all, () =>
        {
            (isLowerFirst ? lower : upper).Dispose();
            (isLowerFirst ? upper : lower).Dispose();
        });
        AssertAllAreGone();
        Assert.AreEqual(1, observer.QueriesHeld);
    }

    [TestMethod]
    public void ButNotOneWhichSomebodyElseHolds()
    {
        using var all = observer.ObserveReadOnlyList(runners);
        var mine = all.ObserveWhere(runner => runner.Minutes > 1);
        using var others = all.ObserveWhere(runner => runner.Minutes > 1);
        var told = 0;
        mine.CollectionChanged += (_, _) => ++told;
        Meanwhile(all, mine.Dispose);
        told = 0;
        runners[1].Minutes = 0;
        CollectionAssert.AreEqual(new[] { runners[0] }, others.ToList());
        Assert.AreEqual(0, told);
    }

    /// <summary>
    /// The handler which holds the change open is that of the query itself
    /// </summary>
    [TestMethod]
    public void AlsoTheOneWhichIsTelling()
    {
        using var all = observer.ObserveReadOnlyList(runners);
        var one = all.ObserveSelect(runner => PrizeFor(runner.Minutes));
        var told = 0;
        one.CollectionChanged += (_, _) =>
        {
            ++told;
            Elsewhere(one.Dispose, one.Dispose);
        };
        runners[0].Minutes = 5;
        Assert.IsEmpty(wrongs, string.Join(Environment.NewLine, wrongs));
        AssertAllAreGone();
        runners[0].Minutes = 6;
        Assert.AreEqual(1, told);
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

    /// <summary>
    /// A screen's thread lets go of what was made for the screen itself, whatever changes behind it
    /// </summary>
    [TestMethod]
    public void WhatAScreenMadeGoesThere()
    {
        var screen = new Screen();
        using var all = observer.ObserveReadOnlyList(runners);
        var shown = all.ObserveUsingSynchronizationContextEventually(screen);
        var views = shown.ObserveSelect(runner => PrizeFor(runner.Minutes));
        using var minutes = all.ObserveSelect(runner => runner.Minutes);
        var there = new Thread(() =>
        {
            views.Dispose();
            shown.Dispose();
        });
        var wereDisposedOf = false;
        minutes.CollectionChanged += (_, _) =>
        {
            there.Start();
            there.Join();
            wereDisposedOf = prizes.TrueForAll(prize => prize.DisposedOn is [{ } on] && on == there);
        };
        runners.Add(new("three", 3));
        screen.Go();
        Assert.IsTrue(wereDisposedOf);
        Assert.HasCount(2, prizes);
    }

    /// <summary>
    /// Whoever asks for one which holds already may wait for it where they are
    /// </summary>
    [TestMethod]
    public void ButAtOnceIfItHoldsWhenAskedFor()
    {
        using var all = observer.ObserveReadOnlyList(runners);
        using var minutes = all.ObserveSelect(one => one.Minutes);
        var isMet = false;
        minutes.CollectionChanged += (_, _) => isMet = new ExpressionObserver().ConditionAsync(() => runners[0].Minutes == 5).IsCompletedSuccessfully;
        runners[0].Minutes = 5;
        Assert.IsTrue(isMet);
    }

    /// <summary>
    /// Whoever waits for a condition may go on elsewhere at once, so that has to wait for the change
    /// </summary>
    [TestMethod]
    public void AndAConditionIsMetOnlyThen()
    {
        var other = new Runner("three", 3);
        var met = new ExpressionObserver().ConditionAsync(() => other.Minutes == 4);
        using var all = observer.ObserveReadOnlyList(runners);
        using var minutes = all.ObserveSelect(one => one.Minutes);
        var isMetTooSoon = false;
        minutes.CollectionChanged += (_, _) =>
        {
            other.Minutes = 4;
            isMetTooSoon = met.IsCompleted;
        };
        runners[0].Minutes = 5;
        Assert.IsFalse(isMetTooSoon);
        Assert.IsTrue(met.IsCompletedSuccessfully);
    }

    int asked;

    public bool Ask(int minutes)
    {
        Interlocked.Increment(ref asked);
        return minutes >= 0;
    }

    /// <summary>
    /// Disposes of a filter while a change is told which it hasn't heard yet, alone or with an observation whose expression makes a query over it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndTheirLambdaIsAskedNoMore(bool isSliced)
    {
        var expressions = new ExpressionObserver();
        var together = new CollectionObserver(expressions);
        using var all = together.ObserveReadOnlyList(runners);
        using var first = all.ObserveSelect(one => one.Minutes);
        var filter = all.ObserveWhere(runner => Ask(runner.Minutes));
        var slice = isSliced ? expressions.Observe(() => filter.ObserveSlice(new Range(0, 1))) : null;
        var during = -1;
        first.CollectionChanged += (_, _) =>
        {
            if (during >= 0)
                return;
            during = 0;
            Elsewhere(() =>
            {
                slice?.Dispose();
                filter.Dispose();
            });
            asked = 0;
        };
        runners[0].Minutes = 5;
        during = asked;
        asked = 0;
        runners[1].Minutes = 7;
        runners.Add(new("three", 3));
        Assert.IsEmpty(wrongs, string.Join(Environment.NewLine, wrongs));
        Assert.AreEqual((0, 0), (during, asked), "during that change, and after it");
    }

    /// <summary>
    /// What was begun goes on, since disposing doesn't wait for it, but only until the change is over
    /// </summary>
    [NotByTheGraph("The graph reads as often as it needs to, which is not as often")]
    [TestMethod]
    public void ButWhatWasBegunGoesOnUntilTheChangeIsOver()
    {
        using var all = observer.ObserveReadOnlyList(runners);
        IDisposable? filter = null;
        filter = all.ObserveWhere(runner => Ask(runner.Minutes));
        runners[0].Asked = () =>
        {
            if (filter is not { } letGo)
                return;
            filter = null;
            Elsewhere(letGo.Dispose);
            asked = 0;
        };
        runners[0].Minutes = 5;
        Assert.AreEqual(1, asked);
        asked = 0;
        runners[0].Minutes = 6;
        runners.Add(new("three", 3));
        Assert.IsEmpty(wrongs, string.Join(Environment.NewLine, wrongs));
        Assert.AreEqual(0, asked);
    }

    /// <summary>
    /// A query which an expression made holds the one it was made over until the change which that expression's own observer is in is over.
    /// Until then its lambda may be asked, once for each change, and afterward no more.
    /// </summary>
    [TestMethod]
    public void AndSoDoesWhatAnotherObserverHolds()
    {
        var expressions = new ExpressionObserver();
        var other = new Runner("other", 1);
        using var all = observer.ObserveReadOnlyList(runners);
        var filter = all.ObserveWhere(runner => Ask(runner.Minutes));
        var slice = expressions.Observe(() => filter.ObserveSlice(new Range(0, 1)));
        using var held = expressions.Observe(one => one.Minutes, other);
        var isDone = false;
        var askedMeanwhile = 0;
        held.PropertyChanged += (_, _) =>
        {
            if (isDone)
                return;
            isDone = true;
            Elsewhere(() =>
            {
                slice.Dispose();
                filter.Dispose();
            });
            asked = 0;
            runners[0].Minutes = 5;
            askedMeanwhile = asked;
        };
        other.Minutes = 2;
        asked = 0;
        runners[0].Minutes = 6;
        Assert.IsTrue(isDone);
        Assert.IsLessThanOrEqualTo(1, askedMeanwhile);
        Assert.IsEmpty(wrongs, string.Join(Environment.NewLine, wrongs));
        Assert.AreEqual(0, asked);
        Assert.AreEqual(1, observer.QueriesHeld);
    }
}
