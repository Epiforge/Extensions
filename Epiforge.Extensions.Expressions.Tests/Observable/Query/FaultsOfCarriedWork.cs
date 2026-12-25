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
}
