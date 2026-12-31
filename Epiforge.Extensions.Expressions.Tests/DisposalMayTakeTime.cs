namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class DisposalMayTakeTime
{
    [TestMethod]
    [DataRow(true, false, "asynchronously")]
    [DataRow(false, false, "at once")]
    [DataRow(true, true, "asynchronously")]
    [DataRow(false, true, "at once")]
    public void OfWhatCanBeDisposedOfEitherWay(bool isPreferred, bool isWaitedFor, string how)
    {
        var options = new ExpressionObserverOptions { PreferAsyncDisposal = isPreferred, BlockOnAsyncDisposal = isWaitedFor };
        Assert.AreEqual(how, HowOneLeaves(options, runner => new Either(runner.Minutes), null));
    }

    [TestMethod]
    public void AndDoesUnlessToldOtherwise()
    {
        var options = new ExpressionObserverOptions();
        Assert.AreEqual((false, true), (options.BlockOnAsyncDisposal, options.PreferAsyncDisposal));
        Assert.AreEqual("asynchronously", HowOneLeaves(options, runner => new Either(runner.Minutes), null));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OfWhatCanBeDisposedOfInNoOtherWay(bool isPreferred)
    {
        var options = new ExpressionObserverOptions { PreferAsyncDisposal = isPreferred };
        Assert.AreEqual("asynchronously", HowOneLeaves(options, runner => new Slow(runner.Minutes), null));
        Assert.AreEqual("asynchronously", HowOneLeaves(options, runner => Marked(runner.Minutes), null));
        Assert.AreEqual("", HowOneLeaves(options, runner => Unmarked(runner.Minutes), null));
    }

    [TestMethod]
    public void ButNotOfWhatGetsItsValuesLater() =>
        Assert.ThrowsExactly<NotSupportedException>(() => HowOneLeaves(new(), runner => new Slow(1) { Number = runner.Minutes }, null));

    [TestMethod]
    public void WhichNobodyWaitsFor()
    {
        var end = new TaskCompletionSource();
        Assert.AreEqual("begun", HowOneLeaves(new(), runner => new Slow(runner.Minutes), end.Task));
        end.SetResult();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnlessTheyAreTo(bool hasContext)
    {
        var before = SynchronizationContext.Current;
        if (hasContext)
            SynchronizationContext.SetSynchronizationContext(new Deaf());
        try
        {
            Assert.AreEqual("asynchronously", HowOneLeaves(new() { BlockOnAsyncDisposal = true }, runner => new Slow(runner.Minutes), Task.Delay(50)));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    [TestMethod]
    public void AndBeginsOnTheThreadWhichMadeTheChange()
    {
        var runner = new Runner("one", 1);
        var tabs = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(one => new Slow(one.Minutes));
        var first = tabs[0];
        runner.Minutes = 2;
        Assert.AreEqual(Environment.CurrentManagedThreadId, first.Thread);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndIsReportedIfItFails(bool isWaitedFor)
    {
        var observer = new CollectionObserver(new ExpressionObserverOptions { BlockOnAsyncDisposal = isWaitedFor });
        var reports = new List<(ObserverFaultKind, object?, string)>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add((e.Kind, e.Subject, e.Exception.Message));
            e.Handled = true;
        };
        var runner = new Runner("one", 1);
        var tabs = observer.ObserveReadOnlyList<Runner>([runner]).ObserveSelect(one => new Slow(one.Minutes));
        var first = tabs[0];
        first.End = Task.FromException(new IOException("full"));
        runner.Minutes = 2;
        Assert.AreEqual((ObserverFaultKind.ValueDisposal, (object?)first, "full"), reports.Single());
        Assert.AreEqual(2, tabs[0].Number);
    }

    [TestMethod]
    public void AlsoOfAKeyAndOfWhatAnExpressionMakes()
    {
        var runner = new Runner("one", 1);
        var groups = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveGroupBy(one => new Slow(one.Minutes));
        var expression = new ExpressionObserver().Observe(one => new Slow(one.Minutes), runner);
        var (key, made) = (groups.Single().Key, expression.Evaluation.Result!);
        runner.Minutes = 2;
        Assert.AreEqual(("asynchronously", "asynchronously"), (key.How, made.How));
        made = expression.Evaluation.Result!;
        expression.Dispose();
        Assert.AreEqual("asynchronously", made.How);
    }

    [TestMethod]
    public void ButNotBeforeAKeyWhichHoldsItEnds()
    {
        var runners = new ObservableRangeCollection<Runner> { new("one", 1), new("two", 1) };
        var groups = new CollectionObserver().ObserveReadOnlyList(runners).ObserveGroupBy(one => new Holder(new Slow(one.Minutes)));
        var held = groups.Single().Key.Held;
        runners.RemoveAt(0);
        Assert.AreEqual((1, ""), (groups.Single().Count, held.How));
        runners.Clear();
        Assert.AreEqual("asynchronously", held.How);
    }

    static string HowOneLeaves<T>(ExpressionObserverOptions options, Expression<Func<Runner, T>> make, Task? end)
        where T : Slow
    {
        var runner = new Runner("one", 1);
        var tabs = new CollectionObserver(options).ObserveReadOnlyList<Runner>([runner]).ObserveSelect(make);
        var first = tabs[0];
        if (end is not null)
            first.End = end;
        runner.Minutes = 2;
        Assert.AreEqual(2, tabs[0].Number);
        return first.How;
    }

    [return: DisposeWhenDiscarded]
    static Slow Marked(int number) =>
        new(number);

    static Slow Unmarked(int number) =>
        new(number);

    class Slow(int number) :
        IAsyncDisposable
    {
        public Task End { get; set; } = Task.CompletedTask;

        public string How { get; protected set; } = "";

        public int Number { get; init; } = number;

        public int Thread { get; private set; }

        public async ValueTask DisposeAsync()
        {
            Thread = Environment.CurrentManagedThreadId;
            How += "begun";
            await End.ConfigureAwait(false);
            How = How == "begun" ? "asynchronously" : $"{How}, asynchronously";
        }
    }

    sealed class Either(int number) :
        Slow(number),
        IDisposable
    {
        public void Dispose() =>
            How += "at once";
    }

    /// <summary>
    /// What holds something which is made for it, and equals any other which holds the same number
    /// </summary>
    sealed class Holder(Slow held)
    {
        public Slow Held { get; } = held;

        public override bool Equals(object? obj) =>
            obj is Holder { Held.Number: var number } && number == Held.Number;

        public override int GetHashCode() =>
            Held.Number;
    }

    /// <summary>
    /// The context of a thread which can do nothing else while it waits
    /// </summary>
    sealed class Deaf :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }
}
