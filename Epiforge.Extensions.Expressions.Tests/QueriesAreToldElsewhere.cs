namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesAreToldElsewhere
{
    static ObservableRangeCollection<Runner> Runners(params int[] minutes) =>
        new(minutes.Select((one, index) => new Runner($"{(char)('a' + index)}", one)));

    [TestMethod]
    public void OnceTheContextGetsToIt()
    {
        var later = new Later();
        var runners = Runners(5, 3, 8, 1);
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveUsingSynchronizationContextEventually(later);
        var fast = copy.ObserveWhere(runner => runner.Minutes < 6).ObserveOrderBy(runner => runner.Minutes);
        var follower = new Follower<Runner>(copy);
        foreach (var edit in new Action[]
        {
            () => runners.Add(new("late", 2)),
            () => runners.InsertRange(1, [new("x", 4), new("y", 9)]),
            () => runners.RemoveRange(2, 2),
            () => runners[0] = new("z", 0),
            () => runners.Move(0, 3),
            () => runners.Reset([new("p", 7), new("q", 2)]),
            runners.Clear,
            () => runners.AddRange([new("r", 3), new("s", 1)])
        })
        {
            var before = copy.ToList();
            edit();
            CollectionAssert.AreEqual(before, copy.ToList());
            CollectionAssert.AreEqual(before, follower.Copy);
            later.Run();
            CollectionAssert.AreEqual(runners, copy.ToList());
            CollectionAssert.AreEqual(runners, follower.Copy);
            CollectionAssert.AreEqual(runners.Where(runner => runner.Minutes < 6).OrderBy(runner => runner.Minutes).ToList(), fast.ToList());
        }
    }

    [TestMethod]
    public void EachChangeInTurnThoughTheContextIsAskedOnce()
    {
        var later = new Later();
        var runners = Runners(1);
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveUsingSynchronizationContextEventually(later);
        var counts = new List<int>();
        copy.CollectionChanged += (_, _) => counts.Add(copy.Count);
        for (var i = 0; i < 3; ++i)
            runners.Add(new("late", i));
        Assert.AreEqual(1, later.Posts);
        later.Run();
        Assert.AreEqual("2, 3, 4", string.Join(", ", counts));
        runners.Clear();
        Assert.AreEqual(2, later.Posts);
        later.Run();
        Assert.AreEqual(0, copy.Count);
    }

    [TestMethod]
    public void InOrderThoughAHandlerHasTheContextGoOn()
    {
        var later = new Later();
        var runners = Runners(1);
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveUsingSynchronizationContextEventually(later);
        var counts = new List<int>();
        copy.CollectionChanged += (_, _) =>
        {
            if (copy.Count == 2)
            {
                runners.Add(new("inside", 5));
                later.Run();
            }
        };
        copy.CollectionChanged += (_, _) => counts.Add(copy.Count);
        runners.Add(new("late", 2));
        runners.Add(new("later", 3));
        later.Run();
        Assert.AreEqual("2, 3, 4", string.Join(", ", counts));
        CollectionAssert.AreEqual(runners, copy.ToList());
    }

    [TestMethod]
    public void InOrderThoughACallbackLetsAHandlerInAgain()
    {
        var runners = Runners(1);
        var accesses = new BlockingCollection<Action>();
        Action Next() =>
            accesses.TryTake(out var access, TimeSpan.FromSeconds(30)) ? access : throw new TimeoutException("the callback was not asked");
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveUsingSynchronizationCallbackEventually(accesses, static (_, accesses, access, _) => ((BlockingCollection<Action>)accesses!).Add(access));
        var counts = new List<int>();
        copy.CollectionChanged += (_, _) =>
        {
            if (copy.Count > 2)
                return;
            var isAskedAgain = false;
            for (var i = 0; !isAskedAgain && i < 3000; ++i)
            {
                runners.Add(new("inside", 5));
                isAskedAgain = accesses.TryTake(out var again, 10);
                again?.Invoke();
            }
            Assert.IsTrue(isAskedAgain);
        };
        copy.CollectionChanged += (_, _) => counts.Add(copy.Count);
        runners.Add(new("late", 2));
        Next()();
        CollectionAssert.AreEqual(Enumerable.Range(2, runners.Count - 1).ToList(), counts);
        CollectionAssert.AreEqual(runners, copy.ToList());
    }

    [TestMethod]
    public void AlsoOneMadeInTheMiddleOfAChange()
    {
        var later = new Later();
        var runners = Runners(1, 2, 3);
        var first = new CollectionObserver().ObserveReadOnlyList(runners).ObserveTake(3);
        IObservableCollectionQuery<Runner>? copy = null;
        first.CollectionChanged += (_, _) => copy ??= first.ObserveUsingSynchronizationContextEventually(later);
        for (var i = 0; i < 2; ++i)
        {
            runners.Insert(0, new("late", i));
            later.Run();
            CollectionAssert.AreEqual(runners.Take(3).ToList(), copy!.ToList());
        }
        var sum = copy!.ObserveSum(runner => runner.Minutes);
        var told = new List<int>();
        sum.PropertyChanged += (_, _) => told.Add(sum.Evaluation.Result);
        runners.Insert(0, new("last", 5));
        later.Run();
        CollectionAssert.AreEqual(new[] { 6 }, told);
    }

    [TestMethod]
    public void NotAnyMoreOnceSomebodyToldEarlierDisposesOfIt()
    {
        var later = new Later();
        var runners = Runners(1);
        var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var fast = all.ObserveWhere(runner => runner.Minutes < 6);
        var copy = all.ObserveUsingSynchronizationContextEventually(later);
        runners.Add(new("early", 2));
        Assert.AreEqual(1, later.Posts);
        fast.CollectionChanged += (_, _) => copy.Dispose();
        runners.Add(new("late", 2));
        Assert.AreEqual((1, true), (later.Posts, copy.IsDisposed));
    }

    [TestMethod]
    public void WhereAValueHearsOfOneChangeOnceThoughItCameInSteps()
    {
        var later = new Later();
        var runners = Runners(1, 2);
        var steps = new CollectionObserver().ObserveReadOnlyList(runners).ObserveIndividualChanges();
        var copy = steps.ObserveUsingSynchronizationContextEventually(later);
        var count = copy.ObserveCount();
        var counts = new List<int>();
        var changes = 0;
        copy.CollectionChanged += (_, _) => ++changes;
        count.PropertyChanged += (_, _) => counts.Add(count.Evaluation.Result);
        runners.AddRange([new("x", 3), new("y", 4), new("z", 5)]);
        runners.RemoveRange(0, 2);
        later.Run();
        Assert.AreEqual("5, 3", string.Join(", ", counts));
        Assert.AreEqual(5, changes);
    }

    [TestMethod]
    public void WithTheFaultOfWhatTheyCopy()
    {
        var later = new Later();
        var runners = Runners(1);
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => 10 / runner.Minutes).ObserveUsingSynchronizationContextEventually(later);
        var told = new List<string?>();
        copy.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Assert.IsNull(copy.OperationFault);
        runners[0].Minutes = 0;
        Assert.IsNull(copy.OperationFault);
        later.Run();
        Assert.IsInstanceOfType<DivideByZeroException>(copy.OperationFault!.InnerException);
        Assert.IsTrue(told.Contains(nameof(copy.OperationFault)));
        Assert.IsInstanceOfType<DivideByZeroException>(copy.ObserveUsingSynchronizationContextEventually(later).OperationFault!.InnerException);
        runners[0].Minutes = 5;
        later.Run();
        Assert.IsNull(copy.OperationFault);
        Assert.AreEqual(2, copy[0]);
    }

    [TestMethod]
    public void AndKeepWhatALambdaMadeUntilEachCopyShowsItNoLonger()
    {
        var (first, second) = (new Later(), new Later());
        var runners = Runners(1, 2);
        var bibs = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => new Wrapper<int>(runner.Minutes));
        var one = bibs.ObserveUsingSynchronizationContextEventually(first);
        var other = bibs.ObserveUsingSynchronizationContextEventually(second);
        var bib = one[0];
        runners[0].Minutes = 7;
        Assert.IsFalse(bib.IsDisposed);
        first.Run();
        Assert.IsFalse(bib.IsDisposed);
        Assert.AreSame(bib, other[0]);
        second.Run();
        Assert.IsTrue(bib.IsDisposed);
        bib = one[1];
        runners.RemoveAt(1);
        first.Run();
        Assert.IsFalse(bib.IsDisposed);
        other.Dispose();
        Assert.IsTrue(bib.IsDisposed);
        bib = one[0];
        runners.Clear();
        one.Dispose();
        Assert.IsTrue(bib.IsDisposed);
    }

    [TestMethod]
    public void ButLetGoOfItsQueriesWhereTheListIsChanged()
    {
        var observer = new CollectionObserver();
        var runners = Runners(1, 2, 3);
        var all = observer.ObserveReadOnlyList(runners);
        var ranks = all.ObserveSelect(runner => all.ObserveCount(other => other.Minutes > runner.Minutes).Evaluation.Result);
        var before = observer.QueriesHeld;
        var copy = ranks.ObserveUsingSynchronizationContextEventually(new Later());
        runners.RemoveAt(0);
        Assert.AreEqual(before, observer.QueriesHeld);
        Assert.HasCount(3, copy);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AndOfItsCopiesTooThoughTheContextHasStopped(bool goesOn)
    {
        var observer = new CollectionObserver();
        var later = new Later();
        var runners = Runners(1, 2);
        runners[0].Splits.Add(1);
        runners[1].Splits.Add(2);
        var copies = observer.ObserveReadOnlyList(runners).ObserveSelect(runner => observer.ObserveReadOnlyList(runner.Splits).ObserveUsingSynchronizationContextEventually(later));
        var shown = copies.ObserveUsingSynchronizationContextEventually(later);
        var splits = shown.ObserveSelectMany(copy => copy);
        var faults = new List<Exception?>();
        splits.PropertyChanged += (_, _) => faults.Add(splits.OperationFault);
        var gone = runners[0];
        var those = observer.ObserveReadOnlyList(gone.Splits);
        var beside = those.ObserveCount();
        those.Dispose();
        var before = observer.QueriesHeld;
        var brief = new Runner("brief", 3);
        brief.Splits.Add(3);
        runners.RemoveAt(0);
        runners.Add(brief);
        runners.Remove(brief);
        var posts = later.Posts;
        gone.Splits.Add(4);
        brief.Splits.Add(5);
        Assert.AreEqual(posts, later.Posts);
        Assert.AreEqual(2, beside.Evaluation.Result);
        if (!goesOn)
        {
            splits.Dispose();
            shown.Dispose();
            copies.Dispose();
            Assert.AreEqual(before - 7, observer.QueriesHeld);
            return;
        }
        runners[0].Splits.Add(6);
        later.Run();
        Assert.AreEqual(before - 2, observer.QueriesHeld);
        Assert.AreEqual("2, 6", string.Join(", ", splits));
        Assert.IsTrue(faults.All(fault => fault is null));
        gone.Splits.Add(7);
        Assert.AreEqual(3, beside.Evaluation.Result);
    }

    [TestMethod]
    public void AlsoWhereTheCopiesShowDictionaries()
    {
        var observer = new CollectionObserver();
        var later = new Later();
        var runners = Runners(1, 2);
        runners[0].Splits.Add(1);
        runners[1].Splits.Add(2);
        var splits = observer.ObserveReadOnlyList(runners).ObserveSelect(runner => observer.ObserveReadOnlyList(runner.Splits).ObserveToDictionary(split => split)).ObserveUsingSynchronizationContextEventually(later).ObserveSelectMany(those => those);
        var faults = new List<Exception?>();
        splits.PropertyChanged += (_, _) => faults.Add(splits.OperationFault);
        var brief = new Runner("brief", 3);
        brief.Splits.Add(3);
        runners.RemoveAt(0);
        runners.Add(brief);
        runners.Remove(brief);
        runners[0].Splits.Add(6);
        later.Run();
        Assert.AreEqual("2, 6", string.Join(", ", splits.Select(split => split.Key)));
        Assert.IsTrue(faults.All(fault => fault is null));
    }

    [TestMethod]
    public void AndNeverHandOverWhatWasDisposedOf()
    {
        var later = new Later();
        var limit = new Runner("limit", 0);
        var bibs = new CollectionObserver().ObserveReadOnlyList(Runners(1, 5, 2)).ObserveWhere(runner => runner.Minutes > limit.Minutes).ObserveSelect(runner => new Wrapper<int>(runner.Minutes));
        var sum = bibs.ObserveSum(bib => bib.Value);
        var copy = bibs.ObserveUsingSynchronizationContextEventually(later);
        var given = new List<(Wrapper<int> Bib, bool IsDisposed)>();
        copy.CollectionChanged += (_, e) => given.AddRange(copy.Concat(e.OldItems?.Cast<Wrapper<int>>() ?? []).Select(bib => (bib, bib.IsDisposed)));
        var bib = copy[0];
        limit.Minutes = 3;
        Assert.AreEqual(5, sum.Evaluation.Result);
        later.Run();
        Assert.IsTrue(given.Any(one => one.Bib == bib));
        Assert.IsFalse(given.Any(one => one.IsDisposed));
        Assert.IsTrue(bib.IsDisposed);
    }

    [TestMethod]
    public void NorForgetItWhereTheCopyIsDisposedOfBeforeTheLastStep()
    {
        var limit = new Runner("limit", 0);
        var bibs = new CollectionObserver().ObserveReadOnlyList(Runners(1, 5, 2)).ObserveWhere(runner => runner.Minutes > limit.Minutes).ObserveSelect(runner => new Wrapper<int>(runner.Minutes));
        var (first, second) = (bibs.ObserveSum(bib => bib.Value), bibs.ObserveCount());
        var copy = bibs.ObserveUsingSynchronizationContextEventually(new Later());
        first.PropertyChanged += (_, _) => { };
        second.PropertyChanged += (_, _) => copy.Dispose();
        var all = bibs.ToList();
        limit.Minutes = 3;
        Assert.AreEqual("True, False, True", string.Join(", ", all.Select(bib => bib.IsDisposed)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhichHoldsForACopyOfACopyToo(bool isMadeLate)
    {
        var (first, second) = (new Later(), new Later());
        var runners = Runners(1, 2);
        var one = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => new Wrapper<int>(runner.Minutes)).ObserveUsingSynchronizationContextEventually(first);
        var other = isMadeLate ? null : one.ObserveUsingSynchronizationContextEventually(second);
        var bib = one[0];
        runners.RemoveAt(0);
        other ??= one.ObserveUsingSynchronizationContextEventually(second);
        second.Run();
        first.Run();
        Assert.AreSame(bib, other[0]);
        Assert.IsFalse(bib.IsDisposed);
        second.Run();
        Assert.AreEqual(1, other.Count);
        Assert.IsTrue(bib.IsDisposed);
    }

    [TestMethod]
    public void AndWhatAHandlerMayUseLastsAsLongAsItRunsThoughTheCopyIsDisposedOf()
    {
        var later = new Later();
        var runners = Runners(1, 2, 3);
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => new Wrapper<int>(runner.Minutes)).ObserveUsingSynchronizationContextEventually(later);
        var bibs = copy.ToList();
        var areUsable = false;
        copy.CollectionChanged += (_, _) =>
        {
            Task.Run(() =>
            {
                copy.Dispose();
                runners.RemoveAt(0);
            }).Wait();
            areUsable = !bibs.Any(bib => bib.IsDisposed);
        };
        runners.RemoveAt(0);
        runners.RemoveAt(0);
        later.Run();
        Assert.IsTrue(areUsable);
        Assert.IsTrue(bibs.All(bib => bib.IsDisposed));
    }

    [TestMethod]
    public void AgainOnceAContextWhichRefusedTakesThem()
    {
        var observer = new CollectionObserver();
        var refusals = new List<(ObserverFaultKind, object?)>();
        observer.UnhandledException += (_, e) =>
        {
            refusals.Add((e.Kind, e.Subject));
            e.Handled = true;
        };
        var later = new Later { IsClosed = true };
        var runners = Runners(1);
        var copy = observer.ObserveReadOnlyList(runners).ObserveUsingSynchronizationContextEventually(later);
        runners.Add(new("late", 2));
        Assert.AreEqual((ObserverFaultKind.ConsumerSynchronization, (object?)later), refusals.Single());
        later.IsClosed = false;
        runners.Add(new("later", 3));
        later.Run();
        CollectionAssert.AreEqual(runners, copy.ToList());
    }

    [TestMethod]
    public void UntilTheyAreDisposedOf()
    {
        var later = new Later();
        var runners = Runners(1);
        var ran = new CollectionObserver().ObserveReadOnlyList(runners).ObserveWhere(runner => runner.Minutes > 0);
        var copy = ran.ObserveUsingSynchronizationContextEventually(later);
        var sum = copy.ObserveSum(runner => runner.Minutes);
        var changes = 0;
        copy.CollectionChanged += (_, _) => ++changes;
        runners.Add(new("late", 2));
        ran.Dispose();
        copy.Dispose();
        Assert.IsTrue(runners[0].IsHeard);
        sum.Dispose();
        Assert.IsFalse(runners[0].IsHeard);
        later.Run();
        runners.Add(new("later", 3));
        Assert.AreEqual((0, 1), (changes, later.Posts));
        Assert.ThrowsException<ObjectDisposedException>(() => copy.ObserveCount());
    }

    /// <summary>
    /// An app may open and close a page any number of times over a list which stays
    /// </summary>
    [TestMethod]
    public void AndNothingOfThemStays()
    {
        using var all = new CollectionObserver().ObserveReadOnlyList(Runners(1, 2));
        var shown = OpenAndClose(all);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(shown.IsAlive);
        Assert.HasCount(2, all);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference OpenAndClose(IObservableCollectionQuery<Runner> all)
    {
        var later = new Later();
        all.ObserveUsingSynchronizationContextEventually(later).Dispose();
        later.Run();
        return new(later);
    }

    [TestMethod]
    public void ByACallbackOnAnotherThread()
    {
        var runners = Runners(1);
        var context = new object();
        var applied = new SemaphoreSlim(0);
        var calls = new List<(object Collection, object Context, bool WriteAccess, bool IsElsewhere)>();
        var thread = Environment.CurrentManagedThreadId;
        var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveUsingSynchronizationCallbackEventually(context, (collection, context, access, writeAccess) =>
        {
            calls.Add((collection, context, writeAccess, Environment.CurrentManagedThreadId != thread));
            access();
            applied.Release();
        });
        runners.Add(new("late", 2));
        Assert.IsTrue(applied.Wait(TimeSpan.FromSeconds(30)));
        CollectionAssert.AreEqual(runners, copy.ToList());
        Assert.AreEqual(((object)copy, context, true, true), calls.Single());
    }

    /// <summary>
    /// An asynchronous lock keeps in such a value what its owner holds, and would take the callback for a part of the owner
    /// </summary>
    [TestMethod]
    public void ByACallbackInNobodysContext()
    {
        var runners = Runners(1);
        var held = new AsyncLocal<string?> { Value = "by the maker" };
        var seen = new BlockingCollection<string>();
        using var copy = new CollectionObserver().ObserveReadOnlyList(runners).ObserveUsingSynchronizationCallbackEventually(new(), (_, _, access, _) =>
        {
            access();
            seen.Add(held.Value ?? "by nobody");
        });
        held.Value = "by the changer";
        runners.Add(new("late", 2));
        Assert.IsTrue(seen.TryTake(out var inCallback, TimeSpan.FromSeconds(30)));
        Assert.AreEqual("by nobody", inCallback);
    }

    [TestMethod]
    public void ByACallbackWhichIsAskedAgainForWhatChangesAsItsRefusalIsReported()
    {
        var observer = new CollectionObserver();
        var runners = Runners(1);
        var isRefusing = true;
        var asked = new SemaphoreSlim(0);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            isRefusing = false;
            runners.Add(new("later", 3));
        };
        var copy = observer.ObserveReadOnlyList(runners).ObserveUsingSynchronizationCallbackEventually(new(), (_, _, access, _) =>
        {
            if (isRefusing)
                throw new InvalidOperationException("not now");
            access();
            asked.Release();
        });
        runners.Add(new("late", 2));
        Assert.IsTrue(asked.Wait(TimeSpan.FromSeconds(5)));
        CollectionAssert.AreEqual(runners, copy.ToList());
    }

    [TestMethod]
    public void ByACallbackWhichPutsItOffOrRefuses()
    {
        var observer = new CollectionObserver();
        var refusals = new List<ObserverFaultKind>();
        var refused = new SemaphoreSlim(0);
        observer.UnhandledException += (_, e) =>
        {
            refusals.Add(e.Kind);
            e.Handled = true;
            refused.Release();
        };
        var runners = Runners(1);
        var called = new SemaphoreSlim(0);
        var isRefusing = true;
        var accesses = new List<Action>();
        var copy = observer.ObserveReadOnlyList(runners).ObserveUsingSynchronizationCallbackEventually(new(), (_, _, access, _) =>
        {
            if (isRefusing)
                throw new InvalidOperationException("not now");
            accesses.Add(access);
            called.Release();
        });
        runners.Add(new("late", 2));
        Assert.IsTrue(refused.Wait(TimeSpan.FromSeconds(30)));
        Assert.AreEqual(ObserverFaultKind.ConsumerSynchronization, refusals.Single());
        isRefusing = false;
        runners.Add(new("later", 3));
        Assert.IsTrue(called.Wait(TimeSpan.FromSeconds(30)));
        Assert.AreEqual(1, copy.Count);
        accesses.Single()();
        CollectionAssert.AreEqual(runners, copy.ToList());
        accesses.Single()();
        CollectionAssert.AreEqual(runners, copy.ToList());
    }

    [TestMethod]
    public void ButNotNowhere()
    {
        var all = new CollectionObserver().ObserveReadOnlyList(Runners(1));
        Assert.ThrowsException<ArgumentNullException>(() => all.ObserveUsingSynchronizationContextEventually(null!));
        Assert.ThrowsException<ArgumentNullException>(() => all.ObserveUsingSynchronizationCallbackEventually(null!, (_, _, _, _) => { }));
        Assert.ThrowsException<ArgumentNullException>(() => all.ObserveUsingSynchronizationCallbackEventually(new(), null!));
    }

    [TestMethod]
    public void AndCopiesMadeInALambdaAreThereAsLongAsACopyShowsThem()
    {
        var later = new Later();
        var observer = new CollectionObserver();
        var runners = Runners(1, 2, 3);
        var limits = new ObservableCollection<int> { 2 };
        var all = observer.ObserveReadOnlyList(runners);
        var windows = observer.ObserveReadOnlyList(limits).ObserveSelect(limit => all.ObserveTake(limit).ObserveUsingSynchronizationContextEventually(later));
        var shown = windows.ObserveUsingSynchronizationContextEventually(later);
        var before = observer.QueriesHeld;
        var window = shown[0];
        var isRunning = false;
        var wasRunning = false;
        window.Disposed += (_, _) => wasRunning = isRunning;
        limits.RemoveAt(0);
        runners.Insert(0, new("late", 0));
        Assert.AreSame(window, shown[0]);
        Assert.IsFalse(window.IsDisposed);
        using (var count = window.ObserveCount())
            Assert.AreEqual(2, count.Evaluation.Result);
        isRunning = true;
        later.Run();
        Assert.IsEmpty(shown);
        Assert.IsTrue(window.IsDisposed);
        Assert.IsTrue(wasRunning);
        Assert.AreEqual(before - 2, observer.QueriesHeld);
    }

    /// <summary>
    /// The contexts of copies which nobody can dispose of but the lambda that made them hold up neither each other nor anything else
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ButNoLongerThanTheirQueryThoughTheContextHasStopped(bool isShown)
    {
        var observer = new CollectionObserver();
        var later = new Later();
        var runners = Runners(1, 2, 3);
        var made = new List<Wrapper<int>>();
        var limits = new ObservableCollection<int> { 1, 2, 3 };
        var all = observer.ObserveReadOnlyList(runners);
        var those = observer.ObserveReadOnlyList(limits);
        var before = observer.QueriesHeld;
        var windows = those.ObserveSelect(limit => all.ObserveTake(limit).ObserveSelect(runner => Noted(made, runner, null)).ObserveUsingSynchronizationContextEventually(later));
        var shown = isShown ? windows.ObserveUsingSynchronizationContextEventually(later) : null;
        limits.RemoveAt(1);
        limits.Add(4);
        runners.RemoveAt(0);
        shown?.Dispose();
        windows.Dispose();
        Assert.AreEqual(before, observer.QueriesHeld);
        Assert.IsTrue(made.All(bib => bib.IsDisposed));
    }

    [return: DisposeWhenDiscarded]
    static Wrapper<int> Noted(List<Wrapper<int>> made, Runner runner, Later? context = null)
    {
        var bib = new Wrapper<int>(runner.Minutes);
        made.Add(bib);
        return bib;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndWhatACopyMadeInALambdaShowsIsThereUntilItsContextHasRun(bool isAnotherLeft)
    {
        var observer = new CollectionObserver();
        var made = new List<Wrapper<int>>();
        var contexts = new ObservableCollection<Later> { new() };
        if (isAnotherLeft)
            contexts.Add(new());
        var all = observer.ObserveReadOnlyList(Runners(1, 2));
        var pages = observer.ObserveReadOnlyList(contexts).ObserveSelect(context => all.ObserveSelect(runner => Noted(made, runner, context)).ObserveUsingSynchronizationContextEventually(context));
        var own = contexts[0];
        var page = pages[0].ObserveWhere(bib => bib.Value > 0);
        var those = page.ToArray();
        contexts.RemoveAt(0);
        contexts.FirstOrDefault()?.Run();
        CollectionAssert.AreEqual(those, page.ToArray());
        Assert.IsFalse(those.Any(bib => bib.IsDisposed));
        own.Run();
        contexts.FirstOrDefault()?.Run();
        page.Dispose();
        Assert.IsTrue(those.All(bib => bib.IsDisposed));
    }

    [TestMethod]
    public void AlsoWhereTheContextHasRunOnlySomeOfWhatWasPosted()
    {
        var observer = new CollectionObserver();
        var later = new Later();
        var made = new List<Wrapper<int>>();
        var runners = Runners(1, 2);
        var limits = new ObservableCollection<int> { 2 };
        var all = observer.ObserveReadOnlyList(runners);
        var shown = observer.ObserveReadOnlyList(limits).ObserveSelect(limit => all.ObserveTake(limit).ObserveSelect(runner => Noted(made, runner, null)).ObserveUsingSynchronizationContextEventually(later)).ObserveUsingSynchronizationContextEventually(later);
        runners.RemoveAt(0);
        limits.Add(2);
        limits.Add(2);
        runners.RemoveAt(0);
        later.Run(2);
        limits.RemoveAt(2);
        for (var i = later.Posts; i > 0; --i)
        {
            Assert.IsFalse(shown.Any(window => window.IsDisposed || window.Any(bib => bib.IsDisposed)));
            later.Run(1);
        }
        Assert.IsTrue(made.All(bib => bib.IsDisposed));
    }

    /// <summary>
    /// What list controls of WPF need, for which single changes are made below the copy
    /// </summary>
    [TestMethod]
    public void InSingleChangesWhereTheQueryBelowTellsSuch()
    {
        var later = new Later();
        var numbers = new ObservableRangeCollection<int>([1, 2]);
        var copy = new CollectionObserver().ObserveReadOnlyList(numbers).ObserveIndividualChanges().ObserveUsingSynchronizationContextEventually(later);
        var follower = new Follower<int>(copy);
        var most = 0;
        copy.CollectionChanged += (_, e) => most = Math.Max(most, Math.Max(e.NewItems?.Count ?? 0, e.OldItems?.Count ?? 0));
        numbers.AddRange([3, 4, 5]);
        numbers.RemoveRange(0, 2);
        later.Run();
        Assert.AreEqual(1, most);
        CollectionAssert.AreEqual(new[] { 3, 4, 5 }, copy.ToArray());
        CollectionAssert.AreEqual(numbers, follower.Copy);
    }

    [TestMethod]
    public void WithoutAFaultWhereAQueryItStillShowsIsGoneAlready()
    {
        var observer = new CollectionObserver();
        var later = new Later();
        var all = observer.ObserveReadOnlyList(Runners(1, 2, 3));
        var limits = new ObservableCollection<int> { 2 };
        var those = observer.ObserveReadOnlyList(limits).ObserveSelect(limit => all.ObserveTake(limit)).ObserveUsingSynchronizationContextEventually(later).ObserveSelectMany(window => window);
        var faults = new List<Exception?>();
        those.PropertyChanged += (_, _) => faults.Add(those.OperationFault);
        limits.Add(1);
        limits.Add(3);
        limits.RemoveAt(1);
        later.Run();
        Assert.IsTrue(faults.All(fault => fault is null));
        Assert.AreEqual("1, 2, 1, 2, 3", string.Join(", ", those.Select(runner => runner.Minutes)));
    }
}
