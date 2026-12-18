namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries of elements which other threads change, which must hold what their elements hold once nothing is changing, whether they observe their elements themselves or build an observation of each
/// </summary>
/// <remarks>
/// Like the rows of <see cref="ConstructionDuringChange"/> and <see cref="ChangesFromSeveralThreads"/>, these cannot force the interleaving they are after and make the attempt many times, looking at the query each time the changing threads have stopped rather than now and then, since a result left stale lasts only until its element next changes. A row which passes has not met the fault rather than proved its absence
/// </remarks>
[TestClass]
public class ElementObservationUnderChange
{
    static readonly TimeSpan duration = TimeSpan.FromSeconds(1);
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Runs threads which change elements, stopping them between changes each time the specified round has been made ready, and counts the rounds whose check found the query wrong
    /// </summary>
    internal static int Wrong(int writerCount, Action<Random> change, Action ready, Func<bool> isRight, Action? after = null)
    {
        var wrong = 0;
        var parked = 0;
        var pausing = false;
        var stop = false;
        Exception? thrown = null;
        using var resume = new ManualResetEventSlim(true);
        var writers = new Thread[writerCount];
        for (var i = 0; i < writers.Length; ++i)
        {
            var seed = i;
            writers[i] = new Thread(() =>
            {
                try
                {
                    var random = new Random(seed);
                    while (!Volatile.Read(ref stop))
                    {
                        if (Volatile.Read(ref pausing))
                        {
                            Interlocked.Increment(ref parked);
                            resume.Wait();
                            Interlocked.Decrement(ref parked);
                            continue;
                        }
                        change(random);
                    }
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }
            })
            { IsBackground = true };
            writers[i].Start();
        }
        try
        {
            var deadline = Environment.TickCount64 + (long)duration.TotalMilliseconds;
            while (wrong == 0 && Environment.TickCount64 < deadline)
            {
                ready();
                resume.Reset();
                Volatile.Write(ref pausing, true);
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) == writers.Length || thrown is not null, patience))
                    throw new TimeoutException("the threads changing the elements never stopped between changes");
                if (!isRight())
                    ++wrong;
                after?.Invoke();
                Volatile.Write(ref pausing, false);
                resume.Set();
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) == 0 || thrown is not null, patience))
                    throw new TimeoutException("the threads changing the elements never went on");
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            Volatile.Write(ref pausing, false);
            resume.Set();
            foreach (var writer in writers)
                writer.Join(patience);
        }
        Assert.IsNull(thrown, "a thread changing the elements threw");
        return wrong;
    }

    static bool IsRight<TElement>(string kind, IReadOnlyList<TElement> source, IEnumerable held, Func<TElement, int> rank)
    {
        switch (kind)
        {
            case "where":
                return held.Cast<TElement>().SequenceEqual(source.Where(element => rank(element) % 2 == 0));
            case "select":
                return held.Cast<int>().SequenceEqual(source.Select(rank));
            default:
                var ordered = held.Cast<TElement>().ToList();
                if (ordered.Count != source.Count)
                    return false;
                for (var i = 1; i < ordered.Count; ++i)
                    if (rank(ordered[i - 1]) > rank(ordered[i]))
                        return false;
                return true;
        }
    }

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void AQueryHoldsWhatElementsArrivingWhileTheyChangeHold(string kind, bool observesElementsDirectly)
    {
        var pool = new ConstructionDuringChange.Ranked[256];
        for (var i = 0; i < pool.Length; ++i)
            pool[i] = new();
        var source = new ObservableRangeCollection<ConstructionDuringChange.Ranked>();
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(ranked => ranked.Rank % 2 == 0),
            "select" => sourceQuery.ObserveSelect(ranked => ranked.Rank),
            _ => sourceQuery.ObserveOrderBy(ranked => (IComparable)ranked.Rank)
        };
        using ((IDisposable)query)
        {
            var arriving = new Random(writersSeed);
            var wrong = Wrong(3, random => pool[random.Next(pool.Length)].Rank = random.Next(1000), () =>
            {
                for (var i = 0; i < 32; ++i)
                    source.Add(pool[arriving.Next(pool.Length)]);
            }, () => IsRight(kind, source, query, ranked => ranked.Rank), source.Clear);
            Assert.AreEqual(0, wrong, "a query did not hold what its elements held once nothing was changing, the elements having arrived while other threads changed them");
        }
    }

    const int writersSeed = 300;

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void AQueryHoldsWhatElementsSeveralThreadsChangeHold(string kind, bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<ChangesFromSeveralThreads.Plain>(new ChangesFromSeveralThreads.Plain[] { new(), new(), new() });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(plain => plain.Value % 2 == 0),
            "select" => sourceQuery.ObserveSelect(plain => plain.Value),
            _ => sourceQuery.ObserveOrderBy(plain => (IComparable)plain.Value)
        };
        using ((IDisposable)query)
        {
            var wrong = Wrong(4, random => source[random.Next(source.Count)].Value = random.Next(1000), () => Thread.SpinWait(20000), () => IsRight(kind, source, query, plain => plain.Value));
            Assert.AreEqual(0, wrong, "a query did not hold what its elements held once nothing was changing, several threads having changed each element at once");
        }
    }

    sealed class HandlerException :
        Exception
    {
    }

    [ThreadStatic]
    static bool reentering;

    [TestMethod]
    [DataRow("where", true, false)]
    [DataRow("where", false, false)]
    [DataRow("select", true, false)]
    [DataRow("select", false, false)]
    [DataRow("order by", true, false)]
    [DataRow("order by", false, false)]
    [DataRow("where", true, true)]
    [DataRow("where", false, true)]
    [DataRow("select", true, true)]
    [DataRow("select", false, true)]
    [DataRow("order by", true, true)]
    [DataRow("order by", false, true)]
    public void AQueryHoldsWhatItsElementsHoldThoughTheyComeAndGoWhileThreadsChangeThemAndHandlersChangeThem(string kind, bool observesElementsDirectly, bool handlersThrow)
    {
        var pool = new ConstructionDuringChange.Ranked[64];
        for (var i = 0; i < pool.Length; ++i)
            pool[i] = new();
        var source = new ObservableRangeCollection<ConstructionDuringChange.Ranked>();
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(ranked => ranked.Rank % 2 == 0),
            "select" => sourceQuery.ObserveSelect(ranked => ranked.Rank),
            _ => sourceQuery.ObserveOrderBy(ranked => (IComparable)ranked.Rank)
        };
        using ((IDisposable)query)
        {
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            void handler(object? sender, NotifyCollectionChangedEventArgs e)
            {
                var random = Random.Shared;
                if (!reentering && random.Next(4) == 0)
                {
                    reentering = true;
                    try
                    {
                        pool[random.Next(pool.Length)].Rank = random.Next(1000);
                    }
                    finally
                    {
                        reentering = false;
                    }
                }
                if (handlersThrow && random.Next(8) == 0)
                    throw onPurpose.Keep(new HandlerException());
            }
            static void attempt(Action action)
            {
                try
                {
                    action();
                }
                catch (HandlerException)
                {
                }
            }
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(handler);
            var coming = new Random(writersSeed);
            var wrong = Wrong(3, random => attempt(() => pool[random.Next(pool.Length)].Rank = random.Next(1000)), () =>
            {
                for (var i = 0; i < 16; ++i)
                    attempt(() =>
                    {
                        if (source.Count > 48 || source.Count > 0 && coming.Next(3) == 0)
                            source.RemoveAt(coming.Next(source.Count));
                        else
                            source.Add(pool[coming.Next(pool.Length)]);
                    });
            }, () => IsRight(kind, source, query, ranked => ranked.Rank));
            ((INotifyCollectionChanged)query).CollectionChanged -= handler;
            Assert.AreEqual(0, wrong, "a query did not hold what its elements held once nothing was changing, elements having come and gone while other threads changed them and handlers of the query's announcements changed them and, where the row says so, threw");
        }
    }
}
