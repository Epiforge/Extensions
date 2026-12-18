namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using static MadeValuesHeldOutOfSight;

/// <summary>
/// Queries kept eventually consistent with their source by a thread of the pool, as threads which change their source are interrupted, and as they are disposed of while it changes
/// </summary>
[TestClass]
[DoNotParallelize]
public class EventualQueriesPastInterrupts
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(5);

    static IObservableCollectionQuery<int> Eventually(IObservableCollectionQuery<int> source, string kind) =>
        Eventually(source, kind, new());

    static IObservableCollectionQuery<int> Eventually(IObservableCollectionQuery<int> source, string kind, object access)
    {
        void synchronize(IEnumerable collection, object context, Action accessMethod, bool writeAccess)
        {
            lock (access)
                accessMethod();
        }
        return kind == "a lock" ? source.ObserveUsingSyncRootEventually(access) : source.ObserveUsingSynchronizationCallbackEventually(access, synchronize);
    }

    static CollectionObserver Observer(ConcurrentQueue<Exception> reports)
    {
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        return observer;
    }

    /// <summary>
    /// A thread changing the source is interrupted again and again, and the query shows what the source holds once it is changed without an interrupt
    /// </summary>
    [TestMethod]
    [DataRow("a lock")]
    [DataRow("a callback")]
    public void InterruptsOfAThreadWhichChangesTheSourceNeverStopTheQuery(string kind)
    {
        for (var play = 0; play < 300; ++play)
        {
            var reports = new ConcurrentQueue<Exception>();
            var source = new ObservableRangeCollection<int>([1]);
            using var observed = Observer(reports).ObserveReadOnlyList(source);
            var access = new object();
            using var query = Eventually(observed, kind, access);
            string held()
            {
                lock (access)
                    return string.Join(",", query);
            }
            var isDone = false;
            var changing = new Thread(() =>
            {
                for (var i = 0; i < 1000; ++i)
                    try
                    {
                        if (i % 50 == 49)
                            source.Reset([i]);
                        else
                            source.Add(i);
                    }
                    catch (ThreadInterruptedException)
                    {
                    }
                Volatile.Write(ref isDone, true);
            }) { IsBackground = true };
            changing.Start();
            while (!Volatile.Read(ref isDone))
            {
                changing.Interrupt();
                Thread.SpinWait(play % 20 * 10);
            }
            Assert.IsTrue(changing.Join(patience), $"the thread changing the source never ended in play {play}");
            Begun(() => source.Reset([7, 8]))();
            Begun(() => source.Add(9))();
            Assert.IsTrue(SpinWait.SpinUntil(() => held() == "7,8,9", patience), $"the query holds {held()} for 7,8,9 in play {play}");
            Assert.AreEqual(0, reports.Count, $"play {play}: {(reports.TryPeek(out var reported) ? reported : null)}");
        }
    }

    /// <summary>
    /// A query disposed of while its source is being reset lets go of it and reports nothing
    /// </summary>
    [TestMethod]
    [DataRow("a lock")]
    [DataRow("a callback")]
    public void AQueryDisposedOfAsItsSourceIsResetReportsNothing(string kind)
    {
        var reports = new ConcurrentQueue<Exception>();
        var source = new ObservableRangeCollection<int>([1]);
        using var observed = Observer(reports).ObserveReadOnlyList(source);
        var isDone = false;
        var changing = Begun(() =>
        {
            for (var i = 0; !Volatile.Read(ref isDone); ++i)
                source.Reset([i]);
        });
        for (var play = 0; play < 2000; ++play)
        {
            var query = Eventually(observed, kind);
            Thread.SpinWait(play % 20 * 20);
            query.Dispose();
        }
        Volatile.Write(ref isDone, true);
        changing();
        Assert.AreEqual(0, reports.Count, $"{(reports.TryPeek(out var reported) ? reported : null)}");
    }

    /// <summary>
    /// A query is told of each change by itself, in the order they were made, a reset behind those heard before it, its callback being called once for each and never again before it returns
    /// </summary>
    [TestMethod]
    public void EachChangeIsDeliveredByItselfInOrder()
    {
        var source = new ObservableRangeCollection<int>([0]);
        using var observed = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
        using var isHeld = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        var inside = 0;
        var overlaps = 0;
        var calls = 0;
        var told = new ConcurrentQueue<string>();
        using var query = observed.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, act, _) =>
        {
            if (Interlocked.Increment(ref inside) != 1)
                Interlocked.Increment(ref overlaps);
            isHeld.Set();
            mayGoOn.Wait();
            act();
            Interlocked.Increment(ref calls);
            Interlocked.Decrement(ref inside);
        });
        query.CollectionChanged += (_, e) => told.Enqueue($"{e.Action} {string.Join(",", (e.NewItems ?? e.OldItems ?? (IList)query.ToList()).Cast<int>())}");
        source.Add(1);
        isHeld.Wait();
        source.Add(2);
        source.Reset([5]);
        source.Add(6);
        source.RemoveAt(0);
        mayGoOn.Set();
        Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref calls) == 5, patience), $"{calls} calls");
        Assert.AreEqual("Add 1; Add 2; Reset 5; Add 6; Remove 5", string.Join("; ", told));
        Assert.AreEqual(0, overlaps);
    }

    /// <summary>
    /// What flows with the thread which made a query is what its callback finds, whichever thread changes the source
    /// </summary>
    [TestMethod]
    public void TheCallbackFindsWhatFlowedWithTheThreadWhichMadeTheQuery()
    {
        var flowing = new AsyncLocal<string?> { Value = "made" };
        var found = new ConcurrentQueue<string?>();
        var source = new ObservableRangeCollection<int>([0]);
        using var observed = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
        using var query = observed.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, act, _) =>
        {
            found.Enqueue(flowing.Value);
            act();
        });
        flowing.Value = "changed";
        source.Add(1);
        Assert.IsTrue(SpinWait.SpinUntil(() => query.Count == 2, patience));
        Assert.AreEqual("made", string.Join(",", found));
    }
}
