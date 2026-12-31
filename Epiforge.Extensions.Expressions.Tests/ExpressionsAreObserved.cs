namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ExpressionsAreObserved
{
    static readonly ExpressionObserver observer = new();

    static Runner With(string? name, int minutes, Runner? friend = null) =>
        new(name, minutes) { Friend = friend };

    /// <summary>
    /// Keeps what an expression yielded each time it said that it changed
    /// </summary>
    static List<string> Told<T>(INotifyPropertyChanged observed, Func<(Exception? Fault, T Result)> evaluation)
    {
        var told = new List<string>();
        observed.PropertyChanged += (_, _) => told.Add(Text(evaluation()));
        return told;
    }

    static string Text<T>((Exception? Fault, T Result) evaluation) =>
        evaluation.Fault is { } fault ? $"{fault.GetType().Name} {evaluation.Result}" : $"{evaluation.Result}";

    [TestMethod]
    public void AndHoldWhatTheyYieldNow()
    {
        var (deep, other) = (With("deep", 1), With("other", 7));
        var one = With("one", 0, With("two", 0, deep));
        var captured = one;
        using var given = observer.Observe(runner => runner.Friend!.Friend!.Minutes, one);
        using var none = observer.Observe(() => captured.Friend!.Friend!.Minutes);
        void AssertAre(int minutes) =>
            Assert.AreEqual(((null, minutes), (null, minutes)), (given.Evaluation, none.Evaluation));
        AssertAre(1);
        deep.Minutes = 2;
        AssertAre(2);
        one.Friend!.Friend = other;
        AssertAre(7);
        Assert.IsFalse(deep.IsHeard);
        one.Friend = With("three", 0, deep);
        AssertAre(2);
        Assert.IsFalse(other.IsHeard);
        deep.Minutes = 3;
        AssertAre(3);
    }

    [TestMethod]
    public void WhateverTheyAreGiven()
    {
        var (one, two) = (With("one", 1), With("two", 2));
        var scores = new ObservableCollection<int> { 5 };
        using var ofTwo = observer.Observe((x, y) => x.Minutes + y.Minutes, one, two);
        using var ofThree = observer.Observe((x, y, by) => (x.Minutes + y.Minutes) * by, one, two, 10);
        using var ofAny = observer.Observe<int>((Expression<Func<Runner, ObservableCollection<int>, int>>)((x, them) => x.Minutes + them.Sum()), one, scores);
        one.Minutes = 4;
        scores.Add(6);
        two.Minutes = 3;
        Assert.AreEqual((7, 70, 15), (ofTwo.Evaluation.Result, ofThree.Evaluation.Result, ofAny.Evaluation.Result));
        Assert.AreEqual((one, two, 10), (ofThree.Argument1, ofThree.Argument2, ofThree.Argument3));
        CollectionAssert.AreEqual(new object[] { one, two, 10 }, ofThree.Arguments.ToArray());
        CollectionAssert.AreEqual(new object[] { one, scores }, ofAny.Arguments.ToArray());
        Assert.AreSame(observer, ofTwo.Observer);
    }

    [NotByTheGraph("The graph goes on hearing a branch which it has taken once")]
    [TestMethod]
    public void AndHearTheBranchTheyTakeAlone()
    {
        var (condition, yes, no) = (With("a", 1), With("yes", 10), With("no", 20));
        using var chosen = observer.Observe(() => condition.Minutes > 0 ? yes.Minutes : no.Minutes);
        using var both = observer.Observe((x, y) => x.Minutes > 0 && y.Minutes > 15, condition, yes);
        using var named = observer.Observe((x, y) => x.Name ?? y.Name, condition, no);
        string Now() =>
            $"{chosen.Evaluation.Result} {both.Evaluation.Result} {named.Evaluation.Result}, {yes.IsHeard} {no.IsHeard}";
        Assert.AreEqual("10 False a, True False", Now());
        condition.Minutes = -1;
        Assert.AreEqual("20 False a, False True", Now());
        no.Minutes = 21;
        condition.Name = null;
        no.Name = "later";
        Assert.AreEqual("21 False later, False True", Now());
        yes.Minutes = 16;
        condition.Minutes = 1;
        condition.Name = "b";
        Assert.AreEqual("16 True b, True False", Now());
        yes.Minutes = 15;
        Assert.AreEqual("15 False b, True False", Now());
        using var beside = observer.Observe(runner => runner.Minutes == 1 ? no.Minutes : runner.Friend!.Minutes, condition);
        Assert.IsTrue(no.IsHeard);
        condition.Friend = yes;
        condition.Minutes = 2;
        Assert.IsFalse(no.IsHeard, "one side is captured and the other is not");
    }

    [TestMethod]
    public void AndTellOfAnotherValueAlone()
    {
        var runner = With("one", 10);
        using var tens = observer.Observe(one => one.Minutes / 10, runner);
        var before = new List<int>();
        tens.PropertyChanging += (_, _) => before.Add(tens.Evaluation.Result);
        var told = Told(tens, () => tens.Evaluation);
        runner.Minutes = 15;
        runner.Minutes = 25;
        runner.Name = "other";
        runner.Minutes = 31;
        Assert.AreEqual("2, 3 | 1, 2", $"{string.Join(", ", told)} | {string.Join(", ", before)}");
    }

    [TestMethod]
    public void AndNeverShowAnOldValueBesideAFault()
    {
        var runner = With("one", 10, With("friend", 5));
        using var share = observer.Observe(one => 100 / one.Friend!.Minutes, runner);
        var told = Told(share, () => share.Evaluation);
        runner.Friend!.Minutes = 0;
        runner.Friend = null;
        runner.Friend = With("late", 4);
        runner.Friend.Minutes = 50;
        Assert.AreEqual("DivideByZeroException 0, NullReferenceException 0, 25, 2", string.Join(", ", told));
    }

    [TestMethod]
    public void AndLoseNoChangeMadeMeanwhile()
    {
        var runner = With("one", 1);
        using var first = observer.Observe(one => one.Minutes, runner);
        using var second = observer.Observe(one => one.Minutes * 2, runner);
        var told = Told(second, () => second.Evaluation);
        first.PropertyChanged += (_, _) =>
        {
            if (runner.Minutes < 5)
                ++runner.Minutes;
        };
        runner.Minutes = 2;
        Assert.AreEqual((5, 10), (first.Evaluation.Result, second.Evaluation.Result));
        Assert.AreEqual("10", told[^1]);
        var friend = With("asked", 0);
        runner.Asked = () => friend.Minutes = runner.Asked is null ? 0 : 9;
        using var sum = observer.Observe((x, y) => y.Minutes + x.Minutes, runner, friend);
        runner.Asked = null;
        Assert.AreEqual(14, sum.Evaluation.Result);
    }

    [TestMethod]
    public void UntilTheyAreDisposedOf()
    {
        var (runner, tag) = (With("one", 1, With("friend", 2)), new List<Tag>());
        var observed = observer.Observe(one => new Tag(one.Friend!.Minutes, tag), runner);
        runner.Friend!.Minutes = 3;
        Assert.AreEqual("2 1, 3 0", string.Join(", ", tag));
        var told = Told(observed, () => observed.Evaluation);
        var friend = runner.Friend;
        observed.Dispose();
        Assert.IsFalse(runner.IsHeard || friend.IsHeard);
        Assert.AreEqual("2 1, 3 1", string.Join(", ", tag));
        friend.Minutes = 4;
        Assert.AreEqual(0, told.Count);
        Assert.IsTrue(observed.IsDisposed);
    }

    [TestMethod]
    public void OrTransformAValue()
    {
        var runners = new ObservableCollection<Runner> { With("one", 50), With("two", 70) };
        var first = Race.Observe(runners).ObserveFirst();
        var friend = first.ObserveTransform(runner => runner.Friend!.Minutes);
        var next = friend.ObserveTransform(minutes => minutes + 1);
        var told = Told(next, () => next.Evaluation);
        runners[1].Friend = With("b", 7);
        runners[0].Friend = With("a", 5);
        runners[0].Friend!.Minutes = 6;
        var left = runners[0];
        runners.RemoveAt(0);
        runners.Clear();
        runners.Add(With("c", 1, With("d", 8)));
        Assert.AreEqual("6, 7, 8, InvalidOperationException 0, 9", string.Join(", ", told));
        Assert.IsFalse(left.IsHeard);
        next.Dispose();
        friend.Dispose();
        Assert.IsFalse(runners[0].IsHeard);
        Assert.ThrowsExactly<ObjectDisposedException>(() => friend.ObserveTransform(minutes => minutes));
    }

    [TestMethod]
    public void ThoughTheyLookThroughArrays()
    {
        var runner = With("b", 2);
        string[] names = ["a", "b"];
        int[] minutes = [2, 3];
        string[]? none = null;
        foreach (var (condition, expected) in new (Expression<Func<bool>>, string)[]
        {
            (() => names.Contains(runner.Name), "True, False, False"),
            (() => minutes.Contains(runner.Minutes), "True, False, True"),
            (() => names.Contains(runner.Name, StringComparer.OrdinalIgnoreCase), "True, True, False"),
            (() => names.SequenceEqual(new[] { "a", runner.Name }), "True, False, False"),
            (() => names.SequenceEqual(new[] { "A", runner.Name }, StringComparer.OrdinalIgnoreCase), "True, True, False"),
            (() => minutes.SequenceEqual(new[] { 2, runner.Minutes + 1 }), "True, False, False"),
            (() => names.SequenceEqual(new[] { "a", runner.Name, "c" }), "False, False, False"),
            (() => MemoryExtensions.Contains(none, runner.Name), "False, False, False")
        })
        {
            (runner.Name, runner.Minutes) = ("b", 2);
            using var observed = observer.Observe(condition);
            var seen = $"{observed.Evaluation.Result}";
            (runner.Name, runner.Minutes) = ("B", 5);
            seen += $", {observed.Evaluation.Result}";
            (runner.Name, runner.Minutes) = ("c", 3);
            Assert.AreEqual(expected, $"{seen}, {observed.Evaluation.Result}", $"{condition} {observed.Evaluation.Fault}");
        }
    }

    [NotByTheGraph("The graph lets go of a canceled condition only as its value changes")]
    [TestMethod]
    public async Task AsAConditionToWaitFor()
    {
        var runner = With("one", 1);
        Assert.IsTrue(observer.ConditionAsync(() => runner.Minutes == 1).IsCompletedSuccessfully);
        var later = observer.ConditionAsync(() => runner.Minutes > 5);
        var faulted = observer.ConditionAsync(() => 10 / runner.Minutes == 100);
        using var cancellation = new CancellationTokenSource();
        var canceled = observer.ConditionAsync(() => runner.Minutes > 100, cancellation.Token);
        runner.Minutes = 3;
        Assert.IsFalse(later.IsCompleted || faulted.IsCompleted || canceled.IsCompleted);
        runner.Minutes = 6;
        await later;
        runner.Minutes = 0;
        await Assert.ThrowsExactlyAsync<DivideByZeroException>(() => faulted);
        Assert.IsTrue(runner.IsHeard);
        cancellation.Cancel();
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => canceled);
        Assert.IsTrue(runner.IsHeard, "only whoever makes a change lets go");
        runner.Minutes = 7;
        Assert.IsFalse(runner.IsHeard);
        Assert.IsTrue(observer.ConditionAsync(() => true, cancellation.Token).IsCanceled);
        Assert.AreEqual(0, SynchronizationsPosted());
    }

    /// <summary>
    /// Cancels from another thread and counts what is left to the context the wait began in
    /// </summary>
    static int SynchronizationsPosted()
    {
        var before = SynchronizationContext.Current;
        var context = new Later();
        var runner = With("two", 1);
        using var cancellation = new CancellationTokenSource();
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            _ = observer.ConditionAsync(() => runner.Minutes > 100, cancellation.Token);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
        cancellation.Cancel();
        Assert.IsTrue(runner.IsHeard, "only the context it began in lets go");
        context.Run();
        Assert.IsFalse(runner.IsHeard);
        return context.Waiting.Count;
    }

    sealed class Later :
        SynchronizationContext
    {
        public Queue<Action> Waiting { get; } = [];

        public override void Post(SendOrPostCallback d, object? state) =>
            Waiting.Enqueue(() => d(state));

        public void Run()
        {
            while (Waiting.TryDequeue(out var action))
                action();
        }
    }

    sealed class Tag :
        IDisposable
    {
        public Tag(int number, List<Tag> made)
        {
            this.number = number;
            made.Add(this);
        }

        readonly int number;
        int timesDisposed;

        public void Dispose() =>
            ++timesDisposed;

        public override string ToString() =>
            $"{number} {timesDisposed}";
    }
}
