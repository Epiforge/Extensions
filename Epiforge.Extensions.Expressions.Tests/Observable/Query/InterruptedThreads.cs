namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Threads changing what queries observing their elements themselves read are interrupted, each at most once within a change, wherever the interrupt finds them, and what becomes of each interrupt and of the queries is held to what an interrupt is: the consumer's signal to its own thread
/// </summary>
[TestClass]
public class InterruptedThreads
{
    const int changes = 100;
    const int writers = 3;
    static readonly TimeSpan patience = TimeSpan.FromMinutes(2);

    /// <summary>
    /// An element whose rank, where told to, waits as it is read every so many reads
    /// </summary>
    public sealed class Item(string label, int rank, int waitsEvery) :
        INotifyPropertyChanged
    {
        int rank = rank;
        int reads;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                if (waitsEvery > 0 && Interlocked.Increment(ref reads) % waitsEvery == 0)
                    Thread.Sleep(1);
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        /// <summary>
        /// The rank, read without waiting
        /// </summary>
        public int Settled =>
            Volatile.Read(ref rank);

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            $"{Label}:{Settled}";
    }

    /// <summary>
    /// A thread making changes, and whether it is within one, and so may be interrupted, by which each interrupt is known to have been sent within one change and is looked for before the next
    /// </summary>
    sealed class Writer
    {
        const int between = 0;
        const int interrupted = 3;
        const int interrupting = 2;
        const int within = 1;

        int state;

        public Thread? Thread { get; set; }

        /// <summary>
        /// Makes a change, yielding whether the thread was interrupted within it, how many times it saw an interrupt, as the change throwing it or at its next wait after, and what else the change threw
        /// </summary>
        public (bool Interrupted, int Seen, Exception? Threw) Make(Action change)
        {
            var seen = 0;
            Exception? threw = null;
            Volatile.Write(ref state, within);
            try
            {
                change();
            }
            catch (ThreadInterruptedException)
            {
                ++seen;
            }
            catch (Exception ex)
            {
                threw = ex;
            }
            var wasInterrupted = Interlocked.CompareExchange(ref state, between, within) != within;
            if (wasInterrupted)
                while (Volatile.Read(ref state) != interrupted)
                    Thread.SpinWait(20);
            for (var i = wasInterrupted ? 0 : 1; i < 2; ++i)
                try
                {
                    Thread.Sleep(1);
                }
                catch (ThreadInterruptedException)
                {
                    ++seen;
                }
            return (wasInterrupted, seen, threw);
        }

        public void InterruptWithin()
        {
            if (Interlocked.CompareExchange(ref state, interrupting, within) != within)
                return;
            Thread!.Interrupt();
            Volatile.Write(ref state, interrupted);
        }
    }

    /// <summary>
    /// What went against what an interrupt is, counted by kind, with the first of each kind described
    /// </summary>
    sealed class Ledger
    {
        readonly Dictionary<string, (int Count, string First)> breaches = [];

        public int Interrupts;

        public void Breach(string kind, string description)
        {
            lock (breaches)
                breaches[kind] = breaches.TryGetValue(kind, out var breach) ? (breach.Count + 1, breach.First) : (1, description);
        }

        public override string ToString()
        {
            lock (breaches)
                return string.Join(Environment.NewLine, breaches.OrderBy(breach => breach.Key, StringComparer.Ordinal).Select(breach => $"{breach.Key}: {breach.Value.Count}, the first: {breach.Value.First}"));
        }

        public bool IsEmpty
        {
            get
            {
                lock (breaches)
                    return breaches.Count == 0;
            }
        }
    }

    /// <summary>
    /// A query with a first handler which, where told to, waits every so many announcements, and a second which follows what it announces
    /// </summary>
    sealed class Followed
    {
        readonly List<object> announced;
        int announcements;
        readonly string name;
        readonly IEnumerable query;
        bool reset;

        public Followed(string name, IEnumerable query, int waitsEvery)
        {
            this.name = name;
            this.query = query;
            announced = [.. query.Cast<object>()];
            if (waitsEvery > 0)
                ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
                {
                    if (Interlocked.Increment(ref announcements) % waitsEvery == 0)
                        Thread.Sleep(1);
                };
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => Follow(e);
        }

        void Follow(NotifyCollectionChangedEventArgs e)
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
                reset = true;
            if (reset)
                return;
            if (e.OldItems is { } oldItems && e.Action is not NotifyCollectionChangedAction.Add)
                announced.RemoveRange(e.OldStartingIndex, oldItems.Count);
            if (e.NewItems is { } newItems && e.Action is not NotifyCollectionChangedAction.Remove)
                announced.InsertRange(e.NewStartingIndex, newItems.Cast<object>());
        }

        public void Check(Ledger ledger, IEnumerable<object> expected, string at)
        {
            var holds = query.Cast<object>().ToList();
            var wanted = expected.ToList();
            if (!holds.SequenceEqual(wanted))
                ledger.Breach($"state, {name}", $"{at}: holds {string.Join(",", holds)} where its source gives {string.Join(",", wanted)}");
            if (!reset && !announced.SequenceEqual(holds))
                ledger.Breach($"announcements, {name}", $"{at}: announced {string.Join(",", announced)} where it holds {string.Join(",", holds)}");
        }
    }

    static void Play(int seed, int handlersWaitEvery, int gettersWaitEvery, bool interrupts, Ledger ledger)
    {
        var observer = ElementObservation.Observer(true);
        var items = Enumerable.Range(0, 12).Select(i => new Item($"i{i}", i * 10, gettersWaitEvery)).ToArray();
        var gate = new Item("gate", 50, 0);
        var source = new ObservableRangeCollection<Item>(items);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var where = sourceQuery.ObserveWhere(item => item.Rank > gate.Rank);
        using var select = sourceQuery.ObserveSelect(item => item.Rank + gate.Rank);
        using var orderBy = sourceQuery.ObserveOrderBy(item => item.Rank);
        using var selectOfWhere = where.ObserveSelect(item => item.Rank * 2);
        ElementObservation.AssertObserves(where, true);
        ElementObservation.AssertObserves(select, true);
        ElementObservation.AssertObserves(selectOfWhere, true);
        OrderingObservedDirectly.AssertObserves(orderBy, true);
        var followed = new[] { new Followed("where", where, handlersWaitEvery), new Followed("select", select, handlersWaitEvery), new Followed("order by", orderBy, handlersWaitEvery), new Followed("select of where", selectOfWhere, handlersWaitEvery) };
        var finished = 0;
        using var start = new ManualResetEventSlim();
        var making = Enumerable.Range(0, writers).Select(_ => new Writer()).ToArray();
        for (var w = 0; w < writers; ++w)
        {
            var writer = making[w];
            var number = w;
            writer.Thread = new Thread(() =>
            {
                var random = new Random(seed * 31 + number);
                var arrived = 0;
                start.Wait();
                for (var i = 0; i < changes; ++i)
                {
                    var what = random.Next(10);
                    var item = items[random.Next(items.Length)];
                    var rank = random.Next(100);
                    var (wasInterrupted, seen, threw) = writer.Make(() =>
                    {
                        if (what < 7 || number != 0)
                        {
                            if (what == 0)
                                gate.Rank = rank;
                            else
                                item.Rank = rank;
                        }
                        else if (source.Count > 12)
                            source.RemoveAt(rank % source.Count);
                        else
                            source.Insert(rank % source.Count, new Item($"a{++arrived}", rank, gettersWaitEvery));
                    });
                    if (wasInterrupted)
                        Interlocked.Increment(ref ledger.Interrupts);
                    if (threw is not null)
                        ledger.Breach($"threw {threw.GetType().Name}", $"seed {seed}, writer {number}, change {i}: {threw}");
                    if (seen < (wasInterrupted ? 1 : 0))
                        ledger.Breach("interrupt not seen", $"seed {seed}, writer {number}, change {i}");
                    if (seen > (wasInterrupted ? 1 : 0))
                        ledger.Breach("interrupt seen which was not sent", $"seed {seed}, writer {number}, change {i}: {seen}");
                }
                Interlocked.Increment(ref finished);
            })
            { IsBackground = true };
            writer.Thread.Start();
        }
        var interrupting = new Thread(() =>
        {
            var random = new Random(seed);
            start.Wait();
            while (interrupts && Volatile.Read(ref finished) < writers)
            {
                Thread.SpinWait(random.Next(4000));
#if !NET9_0_OR_GREATER
                Thread.Yield();
#endif
                making[random.Next(writers)].InterruptWithin();
            }
        })
        { IsBackground = true };
        var reading = new Thread(() =>
        {
            start.Wait();
            try
            {
                while (Volatile.Read(ref finished) < writers)
                    foreach (var query in new IEnumerable[] { where, select, orderBy, selectOfWhere })
                        foreach (var _ in query)
                        {
                        }
            }
            catch (Exception ex)
            {
                ledger.Breach($"a reader threw {ex.GetType().Name}", $"seed {seed}: {ex}");
            }
        })
        { IsBackground = true };
        interrupting.Start();
        reading.Start();
        start.Set();
        var deadline = Environment.TickCount64 + (long)patience.TotalMilliseconds;
        foreach (var thread in making.Select(writer => writer.Thread!).Append(interrupting).Append(reading))
            if (!thread.Join((int)Math.Max(1, deadline - Environment.TickCount64)))
            {
                ledger.Breach("left waiting", $"seed {seed}: a thread did not end");
                return;
            }
        if (gettersWaitEvery == 0)
            Check($"seed {seed}, once every thread returned");
        source.Add(new Item("last", 1000, 0));
        Check($"seed {seed}, once each query took one more change");

        void Check(string at)
        {
            followed[0].Check(ledger, source.Where(item => item.Settled > gate.Settled), at);
            followed[1].Check(ledger, source.Select(item => (object)(item.Settled + gate.Settled)), at);
            followed[3].Check(ledger, source.Where(item => item.Settled > gate.Settled).Select(item => (object)(item.Settled * 2)), at);
            var ordered = orderBy.ToList();
            if (!ordered.Select(item => item.Settled).SequenceEqual(source.Select(item => item.Settled).OrderBy(rank => rank)) || !new HashSet<Item>(ordered).SetEquals(source))
                ledger.Breach("state, order by", $"{at}: holds {string.Join(",", ordered)} where its source gives {string.Join(",", source.OrderBy(item => item.Settled))}");
            followed[2].Check(ledger, ordered, at);
        }
    }

    /// <summary>
    /// No interrupt is reported; each is seen by its thread, once, as its change throwing it or at its next wait; no change throws anything else; every query holds what its source gives, as its announcements said, as soon as every thread has returned, or, where getters wait, once it has taken one more change, in whose turn an interrupted getter is evaluated again; and no thread is left waiting, whether the interrupts find threads in handlers' waits, in getters' waits, or, with no consumer's code waiting, in the library's own; and the same holds of the queries where no thread is interrupted, so that what a row finds is the interrupts' doing
    /// </summary>
    [TestMethod]
    [DataRow("handlers", 3, 0, true)]
    [DataRow("getters", 0, 11, true)]
    [DataRow("the library", 0, 0, true)]
    [DataRow("handlers", 3, 0, false)]
    [DataRow("getters", 0, 11, false)]
    [DataRow("the library", 0, 0, false)]
    public void AnInterruptReachesItsThreadOnceAndCostsNoQueryAChange(string waiting, int handlersWaitEvery, int gettersWaitEvery, bool interrupts)
    {
        var ledger = new Ledger();
        using (var reports = UnhandledReports.Expect(_ => true))
        {
            foreach (var seed in Enumerable.Range(1, interrupts ? 6 : 2))
                Play(seed, handlersWaitEvery, gettersWaitEvery, interrupts, ledger);
            foreach (var report in reports.Reports)
                ledger.Breach($"reported {report.Exception.GetType().Name} as {report.Kind}", $"{report.Exception}");
        }
        Assert.AreEqual(interrupts, ledger.Interrupts > 0, "threads were not interrupted where they were to be, or were where they were not, so this row does not try what it is for");
        Assert.IsTrue(ledger.IsEmpty, $"of {ledger.Interrupts} interrupts finding threads in the waits of {waiting}:{Environment.NewLine}{ledger}");
    }
}
