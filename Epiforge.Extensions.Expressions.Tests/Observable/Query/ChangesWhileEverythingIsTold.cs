namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Item = InterruptedPlays.Item;

/// <summary>
/// A query whose source was cut short in telling it of a change by an interrupt is told everything, and announces everything, while other threads go on changing what it reads, and whoever follows its announcements alone never hears of a change of contents it was not told of
/// </summary>
[TestClass]
public class ChangesWhileEverythingIsTold
{
    static readonly TimeSpan bound = TimeSpan.FromSeconds(30);
    static readonly TimeSpan meeting = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Holds what following every announcement leaves, noting each which does not fit what it holds
    /// </summary>
    sealed class Followers
    {
        readonly List<string> wrong = [];
        readonly List<Action> atRest = [];

        void Note(string what)
        {
            lock (wrong)
                wrong.Add(what);
        }

        internal void Follow<T>(string name, IObservableCollectionQuery<T> query)
        {
            var held = query.ToList();
            query.CollectionChanged += (_, e) =>
            {
                lock (held)
                {
                    if (e.Action is NotifyCollectionChangedAction.Reset)
                    {
                        held.Clear();
                        held.AddRange(query.ToList());
                        return;
                    }
                    if (e.OldItems is { } oldItems)
                    {
                        if (e.OldStartingIndex < 0 || e.OldStartingIndex + oldItems.Count > held.Count || !held.GetRange(e.OldStartingIndex, oldItems.Count).SequenceEqual(oldItems.Cast<T>()))
                        {
                            Note($"{name}: {e.Action} takes {string.Join(",", oldItems.Cast<T>())} away at {e.OldStartingIndex} from {string.Join(",", held)}");
                            return;
                        }
                        held.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    }
                    if (e.NewItems is { } newItems)
                    {
                        if (e.NewStartingIndex < 0 || e.NewStartingIndex > held.Count)
                        {
                            Note($"{name}: {e.Action} puts {string.Join(",", newItems.Cast<T>())} at {e.NewStartingIndex} in {string.Join(",", held)}");
                            return;
                        }
                        held.InsertRange(e.NewStartingIndex, newItems.Cast<T>());
                    }
                }
            };
            atRest.Add(() =>
            {
                var now = query.ToList();
                lock (held)
                    if (!held.SequenceEqual(now))
                        Note($"{name}: following its announcements leaves {string.Join(",", held)} for {string.Join(",", now)}");
            });
        }

        internal void Follow<TKey, TValue>(string name, IObservableDictionaryQuery<TKey, TValue> query)
            where TKey : notnull
        {
            var held = new Dictionary<TKey, TValue>(query);
            ((INotifyDictionaryChanged<TKey, TValue>)query).DictionaryChanged += (_, e) =>
            {
                lock (held)
                {
                    if (e.Action is NotifyDictionaryChangedAction.Reset)
                    {
                        held.Clear();
                        foreach (var (key, value) in query.ToList())
                            held.Add(key, value);
                        return;
                    }
                    foreach (var (key, value) in e.OldItems)
                        if (!held.Remove(key, out var was) || !EqualityComparer<TValue>.Default.Equals(was, value))
                            Note($"{name}: {e.Action} takes {value} away for {was}");
                    foreach (var (key, value) in e.NewItems)
                        if (!held.TryAdd(key, value))
                            Note($"{name}: {e.Action} adds {value} where {held[key]} is");
                }
            };
            atRest.Add(() =>
            {
                var now = query.ToList();
                lock (held)
                    if (held.Count != now.Count || now.Any(pair => !held.TryGetValue(pair.Key, out var value) || !EqualityComparer<TValue>.Default.Equals(value, pair.Value)))
                        Note($"{name}: following its announcements leaves {string.Join(",", held.Values)} for {string.Join(",", now.Select(pair => pair.Value))}");
            });
        }

        internal string Wrong
        {
            get
            {
                foreach (var look in atRest)
                    look();
                lock (wrong)
                    return string.Join(Environment.NewLine, wrong.Distinct());
            }
        }
    }

    static FieldInfo Seam(string name) =>
        typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    static CollectionObserver Observer(string mode, List<Exception> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        return observer;
    }

    static IEnumerable<object[]> Rows =>
        from mode in new[] { "direct", "accelerated", "graph" } from play in new[] { "an addition", "a removal", "a replacement", "a move", "a reset" } from meanwhile in new[] { "an element", "another source" } select new object[] { mode, play, meanwhile };

    /// <summary>
    /// Interrupts the delivery of a change at the nth there is, for every n, has another thread make a change before anything is told everything, and others make more each time a query is about to be, which they finish meanwhile wherever nothing holds them back
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DynamicData(nameof(Rows))]
    public void AChangeMadeElsewhereAsAQueryIsToldEverythingIsNeverAnnouncedAgainstContentsNobodyWasToldOf(string mode, string play, string meanwhile)
    {
        var wrong = new List<string>();
        var told = 0;
        var ended = false;
        for (var n = 1; !ended; ++n)
        {
            Assert.IsTrue(n < 2000, "the deliveries never ended");
            var reports = new List<Exception>();
            var observer = Observer(mode, reports);
            var items = Enumerable.Range(1, 6).Select(rank => new Item(rank)).ToArray();
            var source = new ObservableRangeCollection<Item>(items.Take(5));
            var others = new ObservableRangeCollection<Item>(Enumerable.Range(20, 4).Select(rank => new Item(rank)));
            var made = new List<IDisposable>();
            T keep<T>(T query)
                where T : IDisposable
            {
                made.Add(query);
                return query;
            }
            var root = keep(observer.ObserveReadOnlyList(source));
            var otherRanks = keep(keep(observer.ObserveReadOnlyList(others)).ObserveSelect(item => item.Rank));
            var followers = new Followers();
            var ranks = keep(root.ObserveSelect(item => item.Rank));
            var above = keep(root.ObserveWhere(item => item.Rank > 2));
            var dictionary = keep(root.ObserveToDictionary(item => item, item => item.Rank));
            followers.Follow("Select", ranks);
            followers.Follow("Where", above);
            followers.Follow("OrderBy", keep(root.ObserveOrderBy(item => item.Rank)));
            followers.Follow("SelectMany", keep(root.ObserveSelectMany(item => item.Parts)));
            followers.Follow("Concat", keep(ranks.ObserveConcat(otherRanks)));
            followers.Follow("Concat the other way", keep(otherRanks.ObserveConcat(ranks)));
            followers.Follow("Distinct", keep(ranks.ObserveDistinct()));
            followers.Follow("Skip and Take", keep(keep(ranks.ObserveSkip(1)).ObserveTake(3)));
            followers.Follow("Append", keep(ranks.ObserveAppend(100)));
            followers.Follow("IndividualChanges", keep(ranks.ObserveIndividualChanges()));
            followers.Follow("UsingSyncRoot", keep(ranks.ObserveUsingSyncRoot(new object())));
            followers.Follow("ToDictionary", dictionary);
            followers.Follow("Where of a dictionary", keep(dictionary.ObserveWhere((item, rank) => rank > 2)));
            followers.Follow("ToCollection", keep(dictionary.ObserveToCollection((item, rank) => rank)));
            var changing = 0;
            var reached = 0;
            var interrupted = false;
            Seam("Delivering").SetValue(null, (Action<object>)(_ =>
            {
                if (Environment.CurrentManagedThreadId != Volatile.Read(ref changing) || ++reached != n)
                    return;
                interrupted = true;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }));
            var elsewhere = new List<Thread>();
            void change(int number)
            {
                var thread = new Thread(() =>
                {
                    if (meanwhile == "an element")
                        items[0].Rank = 30 + number;
                    else
                        others.Insert(0, new Item(40 + number));
                })
                { IsBackground = true };
                elsewhere.Add(thread);
                thread.Start();
                thread.Join(meeting);
            }
            try
            {
                InterruptedPlays.OnAThread(() =>
                {
                    Volatile.Write(ref changing, Environment.CurrentManagedThreadId);
                    switch (play)
                    {
                        case "an addition":
                            source.Insert(0, items[5]);
                            break;
                        case "a removal":
                            source.RemoveAt(3);
                            break;
                        case "a replacement":
                            source[2] = items[5];
                            break;
                        case "a move":
                            source.Move(0, 3);
                            break;
                        default:
                            source.Reset([items[5], items[2], items[0]]);
                            break;
                    }
                });
                Seam("Delivering").SetValue(null, null);
                ended = !interrupted;
                if (ended)
                    break;
                var telling = 0;
                Seam("DeliveringWhole").SetValue(null, (Action<object>)(_ =>
                {
                    ++told;
                    if (telling < 3)
                        change(++telling);
                }));
                change(0);
                _ = ranks.Count;
            }
            finally
            {
                Seam("Delivering").SetValue(null, null);
                Seam("DeliveringWhole").SetValue(null, null);
            }
            foreach (var thread in elsewhere)
                Assert.IsTrue(thread.Join(bound), "a change made elsewhere never ended");
            if (followers.Wrong is { Length: > 0 } found)
                wrong.Add($"interrupted at delivery {n}:{Environment.NewLine}{found}");
            if (reports.Count > 0)
                wrong.Add($"interrupted at delivery {n}: {reports[0]}");
            for (var i = made.Count - 1; i >= 0; --i)
                made[i].Dispose();
        }
        Assert.IsTrue(told > 0, "nothing was told everything");
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
    }

    /// <summary>
    /// A thread announcing a change it made to a query has got to the first of two handlers as an interrupt cuts another thread short in telling that query of a change, and the query is told everything; the second handler hears of the change before it hears that everything changed
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("direct", "Select")]
    [DataRow("direct", "Where")]
    [DataRow("direct", "OrderBy")]
    [DataRow("accelerated", "Select")]
    [DataRow("accelerated", "Where")]
    [DataRow("accelerated", "OrderBy")]
    public void AChangeBeingAnnouncedIsNotOvertakenByEverything(string mode, string kind)
    {
        var reports = new List<Exception>();
        var items = Enumerable.Range(1, 5).Select(rank => new Item(rank)).ToArray();
        var source = new ObservableRangeCollection<Item>(items);
        var root = Observer(mode, reports).ObserveReadOnlyList(source);
        var followers = new Followers();
        var query = kind switch
        {
            "Select" => (IDisposable)root.ObserveSelect(item => item.Rank),
            "Where" => root.ObserveWhere(item => item.Rank > 2),
            _ => root.ObserveOrderBy(item => item.Rank)
        };
        using var announcing = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var announcer = 0;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref announcer) || announcing.IsSet)
                return;
            announcing.Set();
            goOn.Wait(bound);
        };
        if (query is IObservableCollectionQuery<int> ranks)
            followers.Follow(kind, ranks);
        else
            followers.Follow(kind, (IObservableCollectionQuery<Item>)query);
        var announce = MadeValuesHeldOutOfSight.Begun(() =>
        {
            Volatile.Write(ref announcer, Environment.CurrentManagedThreadId);
            items[2].Rank = kind == "Where" ? 0 : 9;
        });
        Assert.IsTrue(announcing.Wait(bound));
        var changing = 0;
        var interrupted = 0;
        Seam("Delivering").SetValue(null, (Action<object>)(_ =>
        {
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref changing) || Interlocked.Exchange(ref interrupted, 1) != 0)
                return;
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
        }));
        var change = MadeValuesHeldOutOfSight.Begun(() =>
        {
            Volatile.Write(ref changing, Environment.CurrentManagedThreadId);
            try
            {
                source.Insert(0, new Item(7));
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
            }
            _ = root.Count;
        });
        try
        {
            SpinWait.SpinUntil(() => false, TimeSpan.FromMilliseconds(500));
            goOn.Set();
            announce();
            change();
        }
        finally
        {
            Seam("Delivering").SetValue(null, null);
        }
        _ = ((IEnumerable)query).Cast<object>().Count();
        Assert.AreEqual(1, interrupted);
        Assert.AreEqual("", followers.Wrong);
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
        query.Dispose();
        root.Dispose();
    }

    /// <summary>
    /// Where each time a query is to be told everything ends in another interrupt, the library gives that up after a while and reports it, once, and the query is right again with its source's next change; on a thread of the pool the interrupt which cut the source's change short is reported as well, once, before it
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("direct", KindsOfThread.ItsOwn)]
    [DataRow("accelerated", KindsOfThread.ItsOwn)]
    [DataRow("direct", KindsOfThread.ThePools)]
    [DataRow("accelerated", KindsOfThread.ThePools)]
    public void EverythingWhichIsNeverToldForInterruptsIsReportedAsGivenUp(string mode, string thread) =>
        KindsOfThread.Run(thread, () => TellNothingForInterrupts(mode, thread == KindsOfThread.ThePools));

    static void TellNothingForInterrupts(string mode, bool isPools)
    {
        var reports = new List<Exception>();
        var source = new ObservableRangeCollection<Item>(Enumerable.Range(1, 3).Select(rank => new Item(rank)));
        using var root = Observer(mode, reports).ObserveReadOnlyList(source);
        using var ranks = root.ObserveSelect(item => item.Rank);
        var isInterrupted = false;
        Seam("Delivering").SetValue(null, (Action<object>)(_ =>
        {
            if (isInterrupted)
                return;
            isInterrupted = true;
            throw new ThreadInterruptedException();
        }));
        Seam("DeliveringWhole").SetValue(null, (Action<object>)(_ => throw new ThreadInterruptedException()));
        void meeting(Action act)
        {
            try
            {
                act();
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
            }
        }
        try
        {
            meeting(() => source.Add(new Item(4)));
            for (var i = 0; i < 200; ++i)
                meeting(() => _ = ranks.Count);
        }
        finally
        {
            Seam("Delivering").SetValue(null, null);
            Seam("DeliveringWhole").SetValue(null, null);
        }
        var expected = isPools ? 2 : 1;
        Assert.AreEqual(expected, reports.Count, string.Join(Environment.NewLine, reports));
        if (isPools)
        {
            StringAssert.Contains(reports[0].Message, "was met in a change of its source");
            Assert.IsInstanceOfType<ThreadInterruptedException>(reports[0].InnerException);
        }
        Assert.IsInstanceOfType<InvalidOperationException>(reports[^1]);
        source.Add(new Item(5));
        Assert.AreEqual("1,2,3,4,5", string.Join(",", ranks));
        Assert.AreEqual(expected, reports.Count);
    }
}
