namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What work left for another call throws is reported as the fault of whoever left it, and never reaches the call which happens to do it: the call returns as it would have, everything else left is done as well, and the thread holds afterward the locks it held before
/// </summary>
[TestClass]
public class FaultsOfCarriedWork
{
    public class Part(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public Action? Adding { get; set; }

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public string Label { get; } = label;

        public int Rank
        {
            get => Volatile.Read(ref rank);
            set
            {
                Volatile.Write(ref rank, value);
                OnRankStored();
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public Action? Removing { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Adding?.Invoke();
                handlers += value;
            }
            remove
            {
                Removing?.Invoke();
                handlers -= value;
            }
        }

        protected virtual void OnRankStored()
        {
        }

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A part which announces its contents as changing with its rank, so that a value made from it is made again
    /// </summary>
    public sealed class Pile(string label, int rank) :
        Part(label, rank),
        IEnumerable<int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public IEnumerator<int> GetEnumerator()
        {
            yield return Rank;
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        protected override void OnRankStored() =>
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    public sealed class Grumpy(Pile part) :
        IDisposable
    {
        int disposals;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public Pile Part { get; } = part;

        public int Total { get; } = part.Rank;

        public void Dispose()
        {
            Interlocked.Increment(ref disposals);
            throw new InvalidOperationException($"{Part} of {Total}");
        }
    }

    static readonly FieldInfo heldChangeLocks = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuery")!.GetField("heldChangeLocks", BindingFlags.NonPublic | BindingFlags.Static)!;

    static CollectionObserver Make(List<(ObserverFaultKind Kind, Exception Exception, object? Subject, object? By)> reports, bool isDirect = true)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = isDirect, UseObservationAcceleration = isDirect };
        options.AddConstructedTypeDisposal(typeof(Grumpy), typeof(Pile));
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add((e.Kind, e.Exception, e.Subject, e.Observation));
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add((e.Kind, e.Exception, e.Subject, e.Query?.ToString()));
        };
        return observer;
    }

    /// <summary>
    /// Does something on a thread of its own, yielding what it threw, having checked that the thread holds no lock afterward by either count the library keeps
    /// </summary>
    static Exception? OnAThread(Action action) =>
        Begun(action)();

    /// <summary>
    /// Does something on a thread of its own, yielding what waits for it to be done and then yields what it threw, as <see cref="OnAThread"/> does
    /// </summary>
    static Func<Exception?> Begun(Action action)
    {
        Exception? thrown = null;
        var left = false;
        var locks = 0;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            left = LibraryLocks.AreHeld;
            locks = (int)heldChangeLocks.GetValue(null)!;
        })
        {
            IsBackground = true
        };
        thread.Start();
        return () =>
        {
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "the thread did not return");
            Assert.IsFalse(left, "the thread is counted as holding a lock of the library");
            Assert.AreEqual(0, locks, "the thread is counted as holding a change lock");
            return thrown;
        };
    }

    static Action InterruptedThenThrowing(Exception? fault)
    {
        var calls = 0;
        return () =>
        {
            if (++calls == 1)
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            if (fault is not null)
                throw fault;
        };
    }

    static IEnumerable<object[]> Calls =>
        from isDirect in new[] { true, false }
        from call in new[] { "reads", "builds an observation", "builds a query", "builds a grouping", "lets go of an observation", "changes a selection", "changes a filter", "changes an ordering", "changes a sum", "adds to a selection", "adds to a grouping", "adds to a lookup", "adds to a dictionary", "changes a key of a grouping" }
        select new object[] { call, isDirect };

    [DataTestMethod]
    [DynamicData(nameof(Calls))]
    public void AHandlerOwedWhichThrowsHarmsNoOtherCall(string call, bool isDirect)
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception, object? Subject, object? By)>();
        var observer = Make(reports, isDirect);
        var fault = new InvalidOperationException("refused");
        var owed = new[] { new Part("before", 1), new Part("bad", 2), new Part("after", 3) };
        var observations = owed.Select(part => observer.ExpressionObserver.Observe((Part x) => x.Rank, part)).ToArray();
        for (var i = 0; i < owed.Length; ++i)
            owed[i].Removing = InterruptedThenThrowing(i == 1 ? fault : null);
        var parts = new[] { new Part("a", 1), new Part("b", 5) };
        var arriving = new Part("c", 7);
        var source = new ObservableRangeCollection<Part>(parts);
        var root = observer.ObserveReadOnlyList(source);
        var synchronized = root.ObserveUsingSyncRoot(new object());
        var onlooker = observer.ExpressionObserver.Observe((Part x) => x.Rank, new Part("onlooker", 4));
        Action act;
        Action check;
        switch (call)
        {
            case "reads":
                var read = 0;
                act = () => read = onlooker.Evaluation.Result;
                check = () => Assert.AreEqual(4, read);
                break;
            case "builds an observation":
                IObservableExpression<Part, int>? built = null;
                act = () => built = observer.ExpressionObserver.Observe((Part x) => x.Rank + 1, parts[0]);
                check = () => Assert.AreEqual(2, built?.Evaluation.Result);
                break;
            case "builds a query":
                IObservableCollectionQuery<int>? query = null;
                act = () =>
                {
                    query = root.ObserveSelect(x => x.Rank + 1);
                    _ = onlooker.Evaluation;
                };
                check = () => CollectionAssert.AreEqual(source.Select(x => x.Rank + 1).ToArray(), query?.ToArray());
                break;
            case "builds a grouping":
                IObservableCollectionQuery<IObservableGrouping<int, Part>>? groupingBuilt = null;
                act = () => groupingBuilt = root.ObserveGroupBy(x => x.Rank);
                check = () => CollectionAssert.AreEquivalent(source.Select(x => x.Rank).Distinct().ToArray(), groupingBuilt?.Select(x => x.Key).ToArray());
                break;
            case "lets go of an observation":
                var other = new Part("other", 8);
                var letGo = observer.ExpressionObserver.Observe((Part x) => x.Rank, other);
                act = letGo.Dispose;
                check = () => Assert.AreEqual(0, other.Handlers);
                break;
            case "changes a selection":
                var selection = root.ObserveSelect(x => x.Rank);
                act = () => parts[0].Rank = 9;
                check = () => CollectionAssert.AreEqual(source.Select(x => x.Rank).ToArray(), selection.ToArray());
                break;
            case "changes a filter":
                var filter = root.ObserveWhere(x => x.Rank > 4);
                act = () => parts[0].Rank = 9;
                check = () => CollectionAssert.AreEqual(source.Where(x => x.Rank > 4).ToArray(), filter.ToArray());
                break;
            case "changes an ordering":
                var ordering = root.ObserveOrderBy(x => x.Rank);
                act = () => parts[0].Rank = 9;
                check = () => CollectionAssert.AreEqual(source.OrderBy(x => x.Rank).ToArray(), ordering.ToArray());
                break;
            case "changes a sum":
                var sum = root.ObserveSum(x => x.Rank);
                act = () => parts[0].Rank = 9;
                check = () => Assert.AreEqual(source.Sum(x => x.Rank), sum.Evaluation.Result);
                break;
            case "adds to a selection":
                var added = root.ObserveSelect(x => x.Rank);
                act = () => source.Add(arriving);
                check = () => CollectionAssert.AreEqual(source.Select(x => x.Rank).ToArray(), added.ToArray());
                break;
            case "adds to a lookup":
                var lookup = root.ObserveToLookup(x => x.Rank);
                act = () => source.Add(arriving);
                check = () => Assert.AreEqual(source.Select(x => x.Rank).Distinct().Count(), ((IReadOnlyCollection<KeyValuePair<int, IObservableGrouping<int, Part>>>)lookup).Count);
                break;
            case "adds to a dictionary":
                var dictionary = root.ObserveToDictionary(x => x.Label, x => x.Rank);
                act = () => source.Add(arriving);
                check = () => Assert.AreEqual(source.Count, dictionary.Count);
                break;
            default:
                var grouping = root.ObserveGroupBy(x => x.Rank);
                act = call == "adds to a grouping" ? () => source.Add(arriving) : () => parts[0].Rank = 9;
                check = () => CollectionAssert.AreEquivalent(source.Select(x => x.Rank).Distinct().ToArray(), grouping.Select(x => x.Key).ToArray());
                break;
        }
        foreach (var observation in observations)
            Assert.IsNull(OnAThread(observation.Dispose));
        Assert.AreEqual(3, owed.Sum(part => part.Handlers));
        var last = new Part("last", 11);
        Assert.IsNull(OnAThread(() =>
        {
            act();
            source.Add(last);
        }), "the call met what the handler owed threw");
        check();
        CollectionAssert.AreEqual(source.ToArray(), synchronized.ToArray());
        Assert.AreEqual("0,1,0", string.Join(",", owed.Select(part => part.Handlers)));
        var (kind, exception, subject, by) = reports.Single();
        Assert.AreEqual(ObserverFaultKind.EventAccessor, kind);
        Assert.AreSame(fault, exception);
        Assert.AreSame(owed[1], subject);
        Assert.AreSame(observations[1], by);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHandlerOfAQueryOwedWhichThrowsIsReportedByThatQuery(bool isDirect)
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception, object? Subject, object? By)>();
        var observer = Make(reports, isDirect);
        var fault = new InvalidOperationException("refused");
        var owed = new[] { new Part("before", 1), new Part("bad", 2), new Part("after", 3) };
        for (var i = 0; i < owed.Length; ++i)
            owed[i].Adding = InterruptedThenThrowing(i == 1 ? fault : null);
        var root = observer.ObserveReadOnlyList(new ObservableRangeCollection<Part>(owed));
        IObservableCollectionQuery<int> query = null!;
        Assert.IsNull(OnAThread(() => query = root.ObserveSelect(x => x.Rank)));
        var onlooker = observer.ExpressionObserver.Observe((Part x) => x.Rank, new Part("onlooker", 4));
        for (var i = 0; i < 3; ++i)
            Assert.IsNull(OnAThread(() => _ = onlooker.Evaluation), "a read met what the handler owed threw");
        owed[0].Rank = 11;
        owed[2].Rank = 13;
        CollectionAssert.AreEqual(new[] { 11, 2, 13 }, query.ToArray());
        Assert.IsTrue(reports.Count > 0);
        foreach (var (kind, exception, subject, by) in reports)
        {
            Assert.AreEqual(ObserverFaultKind.EventAccessor, kind);
            Assert.AreSame(fault, exception);
            Assert.AreSame(owed[1], subject);
            Assert.AreEqual(query.ToString(), by);
        }
    }

    [TestMethod]
    public void ADisposalCarriedToAThreadUnderAChangeLockHarmsNothingThere()
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception, object? Subject, object? By)>();
        var observer = Make(reports);
        var part = new Pile("v", 1);
        var made = observer.ObserveReadOnlyList(new ObservableRangeCollection<Pile>([part])).ObserveSelect(x => new Grumpy(x));
        var held = made[0];
        var changed = new Part("i0", 1);
        var first = observer.ObserveReadOnlyList(new ObservableRangeCollection<Part>([changed]));
        var second = new ObservableRangeCollection<Part>([new("j0", 2)]);
        var secondRoot = observer.ObserveReadOnlyList(second);
        var synchronized = secondRoot.ObserveUsingSyncRoot(new object());
        var reader = first.ObserveConcat(secondRoot).ObserveSelect(x => x.Rank * 10);
        using var busy = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var once = 0;
        reader.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref once, 1) != 0)
                return;
            busy.Set();
            go.Wait(TimeSpan.FromSeconds(30));
        };
        made.CollectionChanged += (_, _) => changed.Rank = 5;
        var under = Begun(() =>
        {
            second.Add(new("j1", 3));
            second.Add(new("j2", 4));
        });
        Assert.IsTrue(busy.Wait(TimeSpan.FromSeconds(30)));
        Assert.IsNull(OnAThread(() => part.Rank = 7));
        Assert.AreEqual(0, held.Disposals);
        go.Set();
        Assert.IsNull(under(), "the change under the lock met what the disposal threw");
        Assert.AreEqual(1, held.Disposals);
        CollectionAssert.AreEqual(second.ToArray(), synchronized.ToArray());
        CollectionAssert.AreEqual(new[] { 50, 20, 30, 40 }, reader.ToArray());
        var (kind, exception, _, by) = reports.Single();
        Assert.AreEqual(ObserverFaultKind.ValueDisposal, kind);
        Assert.AreEqual("v of 1", exception.Message);
        Assert.AreEqual(made.ToString(), by);
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void EveryDisposalCarriedWhichThrowsIsReportedByTheQueryWhichMadeTheValue(bool isLetGoOf, bool isMadeAgain)
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception, object? Subject, object? By)>();
        var observer = Make(reports);
        var parts = new[] { new Pile("a", 1), new Pile("b", 5), new Pile("c", 6) };
        var source = new ObservableRangeCollection<Pile>(parts);
        var made = observer.ObserveReadOnlyList(source).ObserveSelect(x => new Grumpy(x));
        var name = made.ToString();
        var link = new Part("link", 0);
        var reader = made.ObserveSelect(x => x.Total + link.Rank);
        using var busy = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var once = 0;
        void hold()
        {
            if (Interlocked.Exchange(ref once, 1) != 0)
                return;
            busy.Set();
            go.Wait(TimeSpan.FromSeconds(30));
        }
        if (isLetGoOf)
            link.Removing = hold;
        else
            reader.CollectionChanged += (_, _) => hold();
        var reading = Begun(() =>
        {
            if (isLetGoOf)
                reader.Dispose();
            else
                link.Rank = 3;
        });
        Assert.IsTrue(busy.Wait(TimeSpan.FromSeconds(30)));
        Assert.IsNull(OnAThread(() =>
        {
            if (isMadeAgain)
            {
                parts[1].Rank = 7;
                parts[2].Rank = 8;
            }
            else
                source.RemoveRange(1, 2);
        }));
        go.Set();
        Assert.IsNull(reading());
        CollectionAssert.AreEquivalent(new[] { "b of 5", "c of 6" }, reports.Select(x => x.Exception.Message).ToArray());
        Assert.IsTrue(reports.All(x => x.Kind is ObserverFaultKind.ValueDisposal));
        foreach (var (_, _, _, by) in reports)
            Assert.AreEqual(name, by);
    }

    [TestMethod]
    public void AChangeLeftForOnceNoLockIsHeldWhichIsInterruptedThrowsIntoNoCall()
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception, object? Subject, object? By)>();
        var observer = Make(reports);
        var source = new ObservableRangeCollection<int>([1]);
        var root = observer.ObserveReadOnlyList(source);
        var syncRoot = new object();
        var synchronized = root.ObserveUsingSyncRoot(syncRoot);
        var following = root.ObserveUsingSyncRoot(new object());
        var met = false;
        lock (syncRoot)
            Assert.IsNull(OnAThread(() =>
            {
                Thread.CurrentThread.Interrupt();
                source.Add(2);
                try
                {
                    Thread.Sleep(1);
                }
                catch (ThreadInterruptedException)
                {
                    met = true;
                }
            }));
        Assert.IsTrue(met);
        CollectionAssert.AreEqual(new[] { 1, 2 }, following.ToArray());
        source.Add(3);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, synchronized.ToArray());
        Assert.AreEqual(0, reports.Count);
    }
}
