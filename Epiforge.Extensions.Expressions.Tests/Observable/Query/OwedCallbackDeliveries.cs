namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A delivery a consumer's synchronization callback makes, owed since an interrupt cut it short, is made by its source's next change and by no other use of the library, whose thread may hold the lock the callback waits for another thread to take
/// </summary>
[TestClass]
[DoNotParallelize]
public class OwedCallbackDeliveries
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public bool IsInterrupting;

        public int Rank
        {
            get
            {
                if (IsInterrupting)
                {
                    IsInterrupting = false;
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(Timeout.Infinite);
                }
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Hop(object access)
    {
        public int Calls;
        public bool IsInterrupting;

        public void Run(System.Collections.IEnumerable collection, object? context, Action accessMethod, bool writeAccess)
        {
            Interlocked.Increment(ref Calls);
            if (IsInterrupting)
            {
                IsInterrupting = false;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            var done = new CountdownEvent(1);
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                lock (access)
                    accessMethod();
                done.Signal();
            }, null);
            Assert.IsTrue(done.Wait(patience + patience), "the callback waited for its thread longer than its reader was given");
        }
    }

    static bool OnItsOwnThread(Action act, out bool wasInterrupted)
    {
        var met = false;
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                act();
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                met = true;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }) { IsBackground = true };
        thread.Start();
        var isDone = thread.Join(patience);
        Assert.IsNull(thrown, $"{thrown}");
        wasInterrupted = met;
        return isDone;
    }

    static CollectionObserver Observer(ConcurrentQueue<string> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind} {e.Exception}");
        };
        return observer;
    }

    /// <summary>
    /// Where an interrupt ended the callback as a change was delivered, any other use of the library by a thread holding the lock the callback has its own thread take returns, calling the callback not at all, and the source's next change delivers both
    /// </summary>
    [TestMethod]
    [DataRow("read the query's count")]
    [DataRow("read the query's elements")]
    [DataRow("read the query's fault")]
    [DataRow("read its source")]
    [DataRow("read another query")]
    [DataRow("read an observation")]
    [DataRow("make a query over its source")]
    [DataRow("make a query over another collection")]
    [DataRow("make an observation")]
    [DataRow("add a handler to the query")]
    [DataRow("remove a handler from the query")]
    [DataRow("add a handler to another query")]
    [DataRow("remove a handler from another query")]
    [DataRow("add a handler to an observation")]
    [DataRow("remove a handler from an observation")]
    [DataRow("dispose of another query")]
    [DataRow("dispose of an observation")]
    [DataRow("change another collection")]
    [DataRow("change another collection's element")]
    public void ADeliveryAnInterruptCutShortIsMadeByTheSourcesNextChangeRatherThanByAnyOtherUse(string use)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = Observer(reports);
        var source = new ObservableRangeCollection<Ranked>([new(1), new(2), new(3)]);
        var watched = new Ranked(7);
        using var root = observer.ObserveReadOnlyList(source);
        using var ranks = root.ObserveSelect(element => element.Rank);
        using var sum = root.ObserveSum(element => element.Rank);
        using var observation = observer.ExpressionObserver.Observe(() => watched.Rank);
        var other = new ObservableRangeCollection<Ranked>([watched]);
        using var otherRoot = observer.ObserveReadOnlyList(other);
        using var otherRanks = otherRoot.ObserveSelect(element => element.Rank);
        using var disposed = otherRoot.ObserveSelect(element => element.Rank + 1);
        var disposedObservation = observer.ExpressionObserver.Observe(() => watched.Rank + 2);
        IDisposable? made = null;
        void changed(object? sender, NotifyCollectionChangedEventArgs e)
        {
        }
        void told(object? sender, PropertyChangedEventArgs e)
        {
        }
        var access = new object();
        var hop = new Hop(access);
        using var query = ranks.ObserveUsingSynchronizationCallback(access, hop.Run);
        query.CollectionChanged += changed;
        otherRanks.CollectionChanged += changed;
        observation.PropertyChanged += told;
        hop.IsInterrupting = true;
        Assert.IsTrue(OnItsOwnThread(() => source.Add(new(4)), out var wasInterrupted), "the change never ended");
        Assert.IsTrue(wasInterrupted, "the thread which changed the source did not meet its interrupt");
        var calls = Volatile.Read(ref hop.Calls);
        Assert.AreEqual(1, calls);
        string? contents = null;
        Assert.IsTrue(OnItsOwnThread(() =>
        {
            lock (access)
            {
                switch (use)
                {
                    case "read the query's count":
                        _ = query.Count;
                        break;
                    case "read the query's elements":
                        _ = query.Sum();
                        break;
                    case "read the query's fault":
                        _ = query.OperationFault;
                        break;
                    case "read its source":
                        _ = ranks.Count;
                        break;
                    case "read another query":
                        _ = sum.Evaluation.Result;
                        break;
                    case "read an observation":
                        _ = observation.Evaluation.Result;
                        break;
                    case "make a query over its source":
                        made = ranks.ObserveWhere(rank => rank > 1);
                        break;
                    case "make a query over another collection":
                        made = otherRoot.ObserveWhere(element => element.Rank > 1);
                        break;
                    case "make an observation":
                        made = observer.ExpressionObserver.Observe(() => watched.Rank + 3);
                        break;
                    case "add a handler to the query":
                        query.CollectionChanged += changed;
                        break;
                    case "remove a handler from the query":
                        query.CollectionChanged -= changed;
                        break;
                    case "add a handler to another query":
                        otherRanks.CollectionChanged += changed;
                        break;
                    case "remove a handler from another query":
                        otherRanks.CollectionChanged -= changed;
                        break;
                    case "add a handler to an observation":
                        observation.PropertyChanged += told;
                        break;
                    case "remove a handler from an observation":
                        observation.PropertyChanged -= told;
                        break;
                    case "dispose of another query":
                        disposed.Dispose();
                        break;
                    case "dispose of an observation":
                        disposedObservation.Dispose();
                        break;
                    case "change another collection":
                        other.Add(new(8));
                        break;
                    case "change another collection's element":
                        watched.Rank = 8;
                        break;
                    default:
                        Assert.Fail(use);
                        break;
                }
                contents = string.Join(",", query);
            }
        }, out wasInterrupted), "the use never ended");
        Assert.IsFalse(wasInterrupted, "the user was interrupted");
        Assert.AreEqual(calls, Volatile.Read(ref hop.Calls), "the use called the callback");
        made?.Dispose();
        Assert.AreEqual("1,2,3", contents);
        Assert.IsTrue(OnItsOwnThread(() => source.Add(new(5)), out _), "the next change never ended");
        lock (access)
            Assert.AreEqual("1,2,3,4,5", string.Join(",", query));
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
    }

    /// <summary>
    /// Where a read does what is owed by what the query is built over, which so changes, the change reaches the query through the callback no sooner than the source's next change, and the read returns though its thread holds the lock the callback has its own thread take
    /// </summary>
    [TestMethod]
    public void AChangeAReadMakesOfTheQuerysSourceIsDeliveredByTheNextChangeRatherThanByTheRead()
    {
        var reports = new ConcurrentQueue<string>();
        var observer = Observer(reports);
        var changed = new Ranked(3);
        var source = new ObservableRangeCollection<Ranked>([new(1), new(2), changed]);
        using var root = observer.ObserveReadOnlyList(source);
        using var ranks = root.ObserveSelect(element => element.Rank);
        var access = new object();
        var hop = new Hop(access);
        using var query = ranks.ObserveUsingSynchronizationCallback(access, hop.Run);
        Assert.IsTrue(OnItsOwnThread(() =>
        {
            changed.IsInterrupting = true;
            changed.Rank = 9;
        }, out var wasInterrupted), "the change never ended");
        Assert.IsTrue(wasInterrupted, "the thread which changed the element did not meet its interrupt");
        Assert.AreEqual(0, Volatile.Read(ref hop.Calls));
        string? contents = null;
        string? sourceContents = null;
        Assert.IsTrue(OnItsOwnThread(() =>
        {
            lock (access)
            {
                contents = string.Join(",", query);
                sourceContents = string.Join(",", ranks);
            }
        }, out _), "the read never ended");
        Assert.AreEqual(0, Volatile.Read(ref hop.Calls), "a read called the callback");
        Assert.AreEqual("1,2,3 over 1,2,9", $"{contents} over {sourceContents}");
        Assert.IsTrue(OnItsOwnThread(() => source.Add(new(4)), out _), "the next change never ended");
        lock (access)
            Assert.AreEqual("1,2,9,4", string.Join(",", query));
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
    }

    /// <summary>
    /// Where what is owed by what the query is built over is done inside a handler, or a synchronization callback, told of another collection's change, whose thread holds the lock the callback has its own thread take, that change ends without the callback being called for what was owed
    /// </summary>
    [TestMethod]
    [DataRow("a handler")]
    [DataRow("a callback")]
    public void WhatIsOwedDoneInsideAnotherCollectionsChangeIsDeliveredByTheSourcesNextChangeRatherThanAsThatOneEnds(string inside)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = Observer(reports);
        var interrupted = new Ranked(3);
        var source = new ObservableRangeCollection<Ranked>([new(1), new(2), interrupted]);
        using var root = observer.ObserveReadOnlyList(source);
        using var ranks = root.ObserveSelect(element => element.Rank);
        var other = new ObservableRangeCollection<Ranked>([new(7)]);
        using var otherRoot = observer.ObserveReadOnlyList(other);
        using var otherRanks = otherRoot.ObserveSelect(element => element.Rank);
        var access = new object();
        var hop = new Hop(access);
        using var query = ranks.ObserveUsingSynchronizationCallback(access, hop.Run);
        string? sourceContents = null;
        var isOwing = false;
        void owe()
        {
            isOwing = OnItsOwnThread(() =>
            {
                interrupted.IsInterrupting = true;
                interrupted.Rank = 9;
            }, out var wasInterrupted) && wasInterrupted;
            _ = ranks.Count;
        }
        using var otherQuery = otherRanks.ObserveUsingSynchronizationCallback(new object(), (_, _, accessMethod, _) =>
        {
            accessMethod();
            if (inside == "a callback")
                owe();
        });
        if (inside == "a handler")
            otherRanks.CollectionChanged += (_, _) => owe();
        string? contents = null;
        Assert.IsTrue(OnItsOwnThread(() =>
        {
            lock (access)
            {
                other.Add(new(8));
                sourceContents = string.Join(",", ranks);
                contents = string.Join(",", query);
            }
        }, out _), "the other collection's change never ended");
        Assert.IsTrue(isOwing, "nothing was owed inside the other collection's change");
        Assert.AreEqual("1,2,9", sourceContents);
        Assert.AreEqual(0, Volatile.Read(ref hop.Calls), "the other collection's change called the callback");
        Assert.AreEqual("1,2,3", contents);
        Assert.IsTrue(OnItsOwnThread(() => source.Add(new(4)), out _), "the next change never ended");
        lock (access)
            Assert.AreEqual("1,2,9,4", string.Join(",", query));
        Assert.AreEqual(0, reports.Count, string.Join(" ##### ", reports));
    }
}
