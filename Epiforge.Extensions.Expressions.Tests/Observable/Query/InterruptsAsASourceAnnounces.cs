namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An interrupt a thread meets as a source tells the library of a change goes no further than the library's own handler, so that the source goes on to tell whatever else hears it: a thread of its own meets it at its next wait, and one met on a thread of the pool is reported
/// </summary>
[TestClass]
public class InterruptsAsASourceAnnounces
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// An item a change names, the first reading of which waits, its thread interrupted
    /// </summary>
    sealed class WaitingItem(int item) :
        List<int>([item]),
        IList
    {
        bool isRead;

        object? IList.this[int index]
        {
            get
            {
                Wait();
                return this[index];
            }
            set => throw new NotSupportedException();
        }

        void ICollection.CopyTo(Array array, int index)
        {
            Wait();
            array.SetValue(this[0], index);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            Wait();
            return GetEnumerator();
        }

        void Wait()
        {
            if (isRead)
                return;
            isRead = true;
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(10);
        }
    }

    sealed class AnnouncingList(IEnumerable<int> items) :
        List<int>(items),
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void AddAnnouncing(IList added)
        {
            Add(((List<int>)added)[0]);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, Count - 1));
        }
    }

    /// <summary>
    /// A source which announces nothing but its count
    /// </summary>
    interface ICounting :
        INotifyPropertyChanged,
        INotifyPropertyChanging
    {
        void Add(int item);

        void Announce(string moment);
    }

    sealed class CountingList(IEnumerable<int> items) :
        List<int>(items),
        ICounting
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public event PropertyChangingEventHandler? PropertyChanging;

        public void Announce(string moment)
        {
            if (moment == changing)
                PropertyChanging?.Invoke(this, new PropertyChangingEventArgs(nameof(Count)));
            else
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        }
    }

    sealed class CountingDictionary(IEnumerable<int> keys) :
        Dictionary<int, int>(keys.ToDictionary(key => key, key => key)),
        ICounting
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public event PropertyChangingEventHandler? PropertyChanging;

        public void Add(int item) =>
            Add(item, item);

        public void Announce(string moment)
        {
            if (moment == changing)
                PropertyChanging?.Invoke(this, new PropertyChangingEventArgs(nameof(Count)));
            else
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        }
    }

    const string changed = "has changed";
    const string changing = "is to change";
    static readonly string[] threads = [KindsOfThread.ItsOwn, KindsOfThread.ThePools];

    static IEnumerable<object[]> Counts =>
        from kind in new[] { "an untyped list", "a list", "a read-only list", "a read-only dictionary" }
        from moment in new[] { changing, changed }
        from thread in threads
        select new object[] { kind, moment, thread };

    static IEnumerable<object[]> Roots =>
        from kind in new[] { "an untyped sequence", "a sequence", "an untyped list", "a list", "a read-only list", "a flattening" }
        from thread in threads
        select new object[] { kind, thread };

    static CollectionObserver Observer(ConcurrentQueue<Exception> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions()));
        observer.UnhandledException += (_, e) =>
        {
            if (e.Kind != ObserverFaultKind.Interrupt)
                return;
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        return observer;
    }

    static string Said<T>(IEnumerable<T> items) =>
        string.Join(",", items);

    /// <summary>
    /// Does something which is to throw nothing, yielding whether the thread then met an interrupt at its next wait
    /// </summary>
    static bool MeetsAnInterruptAfter(Action act)
    {
        Exception? threw = null;
        try
        {
            act();
        }
        catch (Exception ex)
        {
            threw = ex;
        }
        Assert.IsNull(threw, $"the change threw {threw}");
        try
        {
            Thread.Sleep(1);
            return false;
        }
        catch (ThreadInterruptedException)
        {
            return true;
        }
    }

    static void AssertGivenBack(bool isMet, ConcurrentQueue<Exception> reports, string thread)
    {
        var isPools = thread == KindsOfThread.ThePools;
        Assert.AreEqual(!isPools, isMet, "whether the thread met the interrupt at its next wait");
        Assert.AreEqual(isPools ? 1 : 0, reports.Count, string.Join(Environment.NewLine, reports));
        Assert.IsTrue(reports.All(report => report.InnerException is ThreadInterruptedException), string.Join(Environment.NewLine, reports));
    }

    /// <summary>
    /// A source which announces only its count announces it on a thread which is interrupted as it waits for another to let go of the query the library made of the source, which holds it as a handler of the query's runs; the announcement throws nothing, the source's next handler hears it, the interrupt is given back, and the query, with what is built over it, holds what the source does once the source next announces its count
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Counts))]
    public void AnInterruptedWaitForTheQueryOfASourceWhichAnnouncesItsCountKeepsTheAnnouncementFromNoneOfItsOtherHandlers(string kind, string moment, string thread) =>
        KindsOfThread.Run(thread, () =>
        {
            var reports = new ConcurrentQueue<Exception>();
            var observer = Observer(reports);
            ICounting source = kind == "a read-only dictionary" ? new CountingDictionary([1, 2, 3]) : new CountingList([1, 2, 3]);
            using IDisposable query = kind switch
            {
                "an untyped list" => observer.ObserveList((IList)source),
                "a list" => observer.ObserveList((IList<int>)source),
                "a read-only list" => observer.ObserveReadOnlyList((IReadOnlyList<int>)source),
                _ => observer.ObserveReadOnlyDictionary((IReadOnlyDictionary<int, int>)source)
            };
            var untyped = query as IObservableCollectionQuery<object?>;
            using var projection = untyped?.ObserveSelect(item => (int)item! * 10);
            string held() =>
                query switch
                {
                    IObservableCollectionQuery<object?> => $"{Said(untyped!)} and {Said(projection!)}",
                    IObservableCollectionQuery<int> list => Said(list),
                    _ => Said(((IReadOnlyDictionary<int, int>)query).Keys.OrderBy(key => key))
                };
            using var isHeld = new ManualResetEventSlim();
            using var letGo = new ManualResetEventSlim();
            void hold()
            {
                if (isHeld.IsSet)
                    return;
                isHeld.Set();
                letGo.Wait(patience);
            }
            if (untyped is not null)
                untyped.CollectionChanged += (_, _) => hold();
            else if (moment == changing)
                ((INotifyPropertyChanging)query).PropertyChanging += (_, _) => hold();
            else
                ((INotifyPropertyChanged)query).PropertyChanged += (_, _) => hold();
            var announcing = Thread.CurrentThread;
            var heard = 0;
            void hear()
            {
                if (Thread.CurrentThread == announcing)
                    ++heard;
            }
            source.PropertyChanging += (_, _) => hear();
            source.PropertyChanged += (_, _) => hear();
            var holder = Task.Factory.StartNew(() => source.Announce(moment), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            bool isMet;
            try
            {
                Assert.IsTrue(isHeld.Wait(patience), "no handler of the query held it");
                source.Add(4);
                Thread.CurrentThread.Interrupt();
                isMet = MeetsAnInterruptAfter(() => source.Announce(moment));
            }
            finally
            {
                letGo.Set();
                ((IAsyncResult)holder).AsyncWaitHandle.WaitOne(patience);
            }
            Assert.AreEqual(1, heard, "the source's next handler did not hear the announcement");
            AssertGivenBack(isMet, reports, thread);
            source.Add(5);
            source.Announce(changed);
            Assert.AreEqual(untyped is null ? "1,2,3,4,5" : "1,2,3,4,5 and 10,20,30,40,50", held());
        });

    /// <summary>
    /// A sequence two observers observe announces an addition, the reading of whose item for the first meets an interrupt; the announcement throws nothing, the query of either observer holds what the sequence does, and the interrupt is given back
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Roots))]
    public void AnInterruptMetReadingWhatAnAnnouncementNamesKeepsTheAnnouncementFromNoOtherObserver(string kind, string thread) =>
        KindsOfThread.Run(thread, () =>
        {
            var reports = new ConcurrentQueue<Exception>();
            var source = new AnnouncingList([1, 2]);
            IEnumerable observe()
            {
                var observer = Observer(reports);
                return kind switch
                {
                    "an untyped sequence" => observer.ObserveEnumerable((IEnumerable)source),
                    "a sequence" => observer.ObserveEnumerable((IEnumerable<int>)source),
                    "an untyped list" => observer.ObserveList((IList)source),
                    "a list" => observer.ObserveList((IList<int>)source),
                    "a flattening" => observer.ObserveReadOnlyList<IEnumerable<int>>([source]).ObserveSelectMany(one => one),
                    _ => observer.ObserveReadOnlyList((IReadOnlyList<int>)source)
                };
            }
            var first = observe();
            using var letsGoOfFirst = (IDisposable)first;
            var second = observe();
            using var letsGoOfSecond = (IDisposable)second;
            var isMet = MeetsAnInterruptAfter(() => source.AddAnnouncing(new WaitingItem(3)));
            Assert.AreEqual("1,2,3; 1,2,3", $"{Said(first.Cast<object>())}; {Said(second.Cast<object>())}");
            AssertGivenBack(isMet, reports, thread);
        });
}
