namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What the library made of the values a view which applies its changes later shows, or is yet to show, is disposed of only once the change which takes it away has been applied, and then exactly once, while what the consumer made is never disposed of
/// </summary>
[TestClass]
public class MadeValuesBehindEventuallyViews
{
    const int bound = 30000;

    public sealed class Item(string name) :
        PropertyChangeNotifier
    {
        int rank;

        public string Name =>
            name;

        public int Rank
        {
            get => rank;
            set => SetBackedProperty(ref rank, in value);
        }
    }

    public sealed class Made(string name) :
        IDisposable
    {
        int disposals;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public string Name =>
            name;

        public void Dispose() =>
            Interlocked.Increment(ref disposals);

        public static Made Of(ConcurrentQueue<Made> all, string name)
        {
            var made = new Made(name);
            all.Enqueue(made);
            return made;
        }
    }

    public readonly record struct Wrapped(Made Made, int Number);

    /// <summary>
    /// A view, with what lets it apply what it has heard and what keeps it from doing so
    /// </summary>
    sealed class Gate :
        SynchronizationContext
    {
        readonly ConcurrentQueue<Action> held = new();
        bool isOpen;

        public bool HoldsAny =>
            !held.IsEmpty;

        public void Hold(Action action)
        {
            lock (held)
                if (!isOpen)
                {
                    held.Enqueue(action);
                    return;
                }
            Run(action);
        }

        public void Open()
        {
            lock (held)
                isOpen = true;
            Pump();
        }

        public override void Post(SendOrPostCallback d, object? state) =>
            Hold(() => d(state));

        public void Pump()
        {
            while (held.TryDequeue(out var action))
                Run(action);
        }

        public void Close()
        {
            lock (held)
                isOpen = false;
        }

        void Run(Action action)
        {
            lock (this)
            {
                var previous = Current;
                SetSynchronizationContext(this);
                try
                {
                    action();
                }
                finally
                {
                    SetSynchronizationContext(previous);
                }
            }
        }
    }

    static IObservableCollectionQuery<T> View<T>(IObservableCollectionQuery<T> source, string kind, Gate gate) =>
        kind == "context" ? source.ObserveUsingSynchronizationContextEventually(gate) : source.ObserveUsingSynchronizationCallbackEventually(gate, (_, _, accessMethod, _) => gate.Hold(accessMethod));

    static CollectionObserver Observer(string mode, ConcurrentQueue<string> reports)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddMethodReturnValueDisposal(typeof(Made).GetMethod(nameof(Made.Of))!);
        var observer = new CollectionObserver(new ExpressionObserver(options));
        observer.UnhandledException += (_, e) =>
        {
            reports.Enqueue(e.Exception.ToString());
            e.Handled = true;
        };
        return observer;
    }

    static string Unsettled(IEnumerable<Made> all) =>
        string.Join(", ", all.Where(made => made.Disposals != 1).Take(5).Select(made => $"{made.Name} disposed of {made.Disposals} time(s)"));

    static void Until(Func<bool> condition, string what) =>
        Assert.IsTrue(SpinWait.SpinUntil(condition, bound), what);

    static void Play<T>(string mode, string kind, string change, ConcurrentQueue<Made> all, Expression<Func<Item, T>> selector, Func<T, Made> part)
    {
        var reports = new ConcurrentQueue<string>();
        var (a, b, c) = (new Item("a"), new Item("b"), new Item("c"));
        var items = new ObservableRangeCollection<Item>([a, b]);
        var gate = new Gate();
        using (var source = Observer(mode, reports).ObserveReadOnlyList(items))
        using (var made = source.ObserveSelect(selector))
        {
            var view = View(made, kind, gate);
            var shown = view.ToList();
            switch (change)
            {
                case "leaves":
                    items.Remove(a);
                    break;
                case "is replaced":
                    items[0] = c;
                    break;
                case "is made again":
                    ++a.Rank;
                    ++a.Rank;
                    break;
                case "is reset":
                    items.Reset([c]);
                    break;
                case "comes and goes":
                    items.Add(c);
                    items.Remove(c);
                    items.Remove(a);
                    break;
                default:
                    items.Clear();
                    break;
            }
            Until(() => gate.HoldsAny, "nothing was held for the view");
            CollectionAssert.AreEqual(shown, view.ToList(), "the view applied a change before it was let to");
            Assert.IsFalse(view.Any(element => part(element).Disposals != 0), "a value the view still shows was disposed of");
            if (change != "the view is let go of")
            {
                gate.Open();
                Until(() =>
                {
                    lock (gate)
                        return view.SequenceEqual(made);
                }, "the view never came to hold what its source does");
                lock (gate)
                {
                    Assert.IsFalse(view.Any(element => part(element).Disposals != 0), "a value the view shows was disposed of");
                    CollectionAssert.AreEquivalent(made.Select(part).ToList(), all.Where(each => each.Disposals == 0).ToList(), "a value the view no longer shows was not disposed of");
                }
            }
            view.Dispose();
            CollectionAssert.AreEquivalent(made.Select(part).ToList(), all.Where(each => each.Disposals == 0).ToList(), "a value the view held was not disposed of once the view was");
        }
        lock (gate)
            Assert.AreEqual(string.Empty, Unsettled(all));
        Assert.IsTrue(reports.IsEmpty, reports.FirstOrDefault());
    }

    public static IEnumerable<object[]> Changes =>
        from mode in new[] { "graph", "apart", "direct" }
        from kind in new[] { "context", "callback" }
        from shape in new[] { "itself", "tuple", "structure" }
        from change in new[] { "leaves", "is replaced", "is made again", "is reset", "comes and goes", "is cleared", "the view is let go of" }
        select new object[] { mode, kind, shape, change };

    /// <summary>
    /// A view of a collection, whether what it shows is the value made, a tuple a part of which is or a structure a field of which is
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Changes))]
    public void AViewShowsNoDisposedValueBeforeItAppliesAChange(string mode, string kind, string shape, string change)
    {
        var all = new ConcurrentQueue<Made>();
        switch (shape)
        {
            case "itself":
                Play(mode, kind, change, all, item => Made.Of(all, item.Name + item.Rank), made => made);
                break;
            case "tuple":
                Play(mode, kind, change, all, item => ValueTuple.Create(Made.Of(all, item.Name + item.Rank), item.Rank), pair => pair.Item1);
                break;
            default:
                Play(mode, kind, change, all, item => new Wrapped(Made.Of(all, item.Name + item.Rank), item.Rank), wrapped => wrapped.Made);
                break;
        }
    }

    /// <summary>
    /// A view which waits for a lock
    /// </summary>
    [TestMethod]
    [DataRow("graph")]
    [DataRow("apart")]
    [DataRow("direct")]
    public void AViewWaitingForALockShowsNoDisposedValue(string mode)
    {
        var reports = new ConcurrentQueue<string>();
        var all = new ConcurrentQueue<Made>();
        var (a, b) = (new Item("a"), new Item("b"));
        var items = new ObservableRangeCollection<Item>([a, b]);
        var root = new object();
        using (var source = Observer(mode, reports).ObserveReadOnlyList(items))
        using (var made = source.ObserveSelect(item => Made.Of(all, item.Name + item.Rank)))
        using (var view = made.ObserveUsingSyncRootEventually(root))
        {
            lock (root)
            {
                ++a.Rank;
                items.Remove(b);
                Assert.AreEqual(2, view.Count, "the view applied a change without its lock");
                Assert.IsFalse(view.Any(each => each.Disposals != 0), "a value the view still shows was disposed of");
            }
            Until(() =>
            {
                lock (root)
                    return view.SequenceEqual(made);
            }, "the view never came to hold what its source does");
            Until(() => all.Count(each => each.Disposals == 0) == 1, "a value the view no longer shows was not disposed of");
        }
        Until(() => all.All(each => each.Disposals != 0), "a value was not disposed of once nothing held it");
        Assert.AreEqual(string.Empty, Unsettled(all));
        Assert.IsTrue(reports.IsEmpty, reports.FirstOrDefault());
    }

    /// <summary>
    /// A view of a dictionary whose keys and values both hold what was made
    /// </summary>
    [TestMethod]
    [DataRow("graph", "leaves")]
    [DataRow("graph", "is replaced")]
    [DataRow("graph", "is made again")]
    [DataRow("graph", "is cleared")]
    [DataRow("graph", "the view is let go of")]
    [DataRow("direct", "leaves")]
    [DataRow("direct", "is replaced")]
    [DataRow("direct", "is made again")]
    [DataRow("direct", "is cleared")]
    [DataRow("direct", "the view is let go of")]
    public void AViewOfADictionaryShowsNoDisposedKeyOrValue(string mode, string change)
    {
        var reports = new ConcurrentQueue<string>();
        var all = new ConcurrentQueue<Made>();
        var a = new Item("a");
        var pairs = new ObservableDictionary<int, Item> { [1] = a, [2] = new Item("b") };
        var gate = new Gate();
        using (var source = Observer(mode, reports).ObserveReadOnlyDictionary(pairs))
        using (var made = source.ObserveSelect((number, item) => Made.Of(all, "key " + item.Name + item.Rank), (number, item) => ValueTuple.Create(Made.Of(all, "value " + item.Name + item.Rank), number)))
        {
            var view = made.ObserveUsingSynchronizationContextEventually(gate);
            switch (change)
            {
                case "leaves":
                    pairs.Remove(1);
                    break;
                case "is replaced":
                    pairs[1] = new Item("c");
                    break;
                case "is made again":
                    ++a.Rank;
                    break;
                default:
                    pairs.Clear();
                    break;
            }
            Until(() => gate.HoldsAny, "nothing was held for the view");
            Assert.AreEqual(2, view.Count, "the view applied a change before it was let to");
            Assert.IsFalse(view.Any(pair => pair.Key.Disposals != 0 || pair.Value.Item1.Disposals != 0), "a key or value the view still shows was disposed of");
            IEnumerable<Made> held() =>
                made.SelectMany(pair => new[] { pair.Key, pair.Value.Item1 }).ToList();
            if (change != "the view is let go of")
            {
                gate.Open();
                Until(() => view.Count == made.Count && view.All(pair => made.TryGetValue(pair.Key, out var value) && value.Equals(pair.Value)), "the view never came to hold what its source does");
                Assert.IsFalse(view.Any(pair => pair.Key.Disposals != 0 || pair.Value.Item1.Disposals != 0), "a key or value the view shows was disposed of");
            }
            view.Dispose();
            CollectionAssert.AreEquivalent(held().ToList(), all.Where(each => each.Disposals == 0).ToList(), "a value the view held was not disposed of once the view was");
        }
        Assert.AreEqual(string.Empty, Unsettled(all));
        Assert.IsTrue(reports.IsEmpty, reports.FirstOrDefault());
    }

    /// <summary>
    /// An element which announces what it holds, so that what is made for it is made again as that changes, by an observation made directly as well
    /// </summary>
    public sealed class Numbers :
        ObservableRangeCollection<int>
    {
        public List<Key> Keys { get; } = [];
    }

    /// <summary>
    /// A key made for a collection, equal to every other made for one of as many numbers
    /// </summary>
    public sealed class Key :
        IDisposable
    {
        public Key(Numbers numbers)
        {
            Count = numbers.Count;
            numbers.Keys.Add(this);
        }

        public int Count { get; }

        public int Disposals { get; private set; }

        public Action? Hashing { get; set; }

        public void Dispose() =>
            ++Disposals;

        public override bool Equals(object? obj) =>
            obj is Key other && other.Count == Count;

        public override int GetHashCode()
        {
            Hashing?.Invoke();
            return Count;
        }
    }

    /// <summary>
    /// A key a lookup took over, as its element left on one thread while the observation which made the key had made another on a second, is counted as held by the lookup as well as by a view which shows it, so that neither has it disposed of before the other lets go of it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AViewShowsNoDisposedKeyALookupTookOver(bool viewEndsFirst)
    {
        var reports = new ConcurrentQueue<string>();
        var (a, b) = (new Numbers(), new Numbers());
        var items = new ObservableRangeCollection<Numbers>([a]);
        var gate = new Gate();
        using (var source = Observer("direct", reports).ObserveReadOnlyList(items))
        using (var lookup = source.ObserveToLookup(numbers => new Key(numbers)))
        using (var keys = ((IObservableCollectionQuery<IObservableGrouping<Key, Numbers>>)lookup).ObserveSelect(group => group.Key))
        using (var view = keys.ObserveUsingSynchronizationContextEventually(gate))
        {
            var shown = view.Single();
            var adding = new Thread(() => a.Add(1))
            {
                IsBackground = true
            };
            var isAsked = false;
            shown.Hashing = () =>
            {
                if (isAsked)
                    return;
                isAsked = true;
                adding.Start();
                SpinWait.SpinUntil(() => a.Keys.Count == 2 && adding.ThreadState.HasFlag(ThreadState.WaitSleepJoin), bound);
            };
            items.Remove(a);
            shown.Hashing = null;
            Assert.IsTrue(isAsked, "the lookup never looked for the key");
            Assert.IsTrue(adding.Join(bound), "the change to the element never ended");
            Assert.AreEqual(2, a.Keys.Count, "the key was not made again");
            Assert.AreSame(shown, keys.Single(), "the lookup did not keep the key");
            Assert.AreEqual(0, shown.Disposals, "the key was disposed of as its element left");
            if (viewEndsFirst)
            {
                view.Dispose();
                Assert.AreEqual(0, shown.Disposals, "the key was disposed of as the view let go of it, though the lookup shows it");
            }
            items.Add(b);
            Assert.AreNotSame(shown, keys.Single(), "the lookup did not come to stand on another key");
            Assert.AreEqual(viewEndsFirst ? 1 : 0, shown.Disposals, "as the lookup let go of the key");
            view.Dispose();
            Assert.AreEqual(1, shown.Disposals, "once neither held the key");
        }
        Assert.AreEqual(string.Empty, string.Join(", ", a.Keys.Concat(b.Keys).Where(key => key.Disposals != 1).Select(key => $"{key.Count} disposed of {key.Disposals} time(s)")));
        Assert.IsTrue(reports.IsEmpty, reports.FirstOrDefault());
    }

    /// <summary>
    /// Objects of the consumer's own which could be disposed of, shown as they are or handed on by a lambda, are never disposed of, however the view comes to show them and stop
    /// </summary>
    [TestMethod]
    [DataRow("context", false)]
    [DataRow("context", true)]
    [DataRow("callback", false)]
    [DataRow("callback", true)]
    public void TheConsumersOwnObjectsAreNeverDisposedOf(string kind, bool throughATuple)
    {
        var reports = new ConcurrentQueue<string>();
        List<Made> own = [.. Enumerable.Range(0, 4).Select(number => new Made(number.ToString()))];
        var items = new ObservableRangeCollection<Made>(own.Take(3));
        var gate = new Gate();
        using (var source = Observer("graph", reports).ObserveReadOnlyList(items))
        {
            void PlayOver<T>(IObservableCollectionQuery<T> shown)
            {
                using var view = View(shown, kind, gate);
                items.RemoveAt(0);
                items[0] = own[3];
                gate.Open();
                Until(() =>
                {
                    lock (gate)
                        return view.SequenceEqual(shown);
                }, "the view never came to hold what its source does");
                gate.Close();
                items.Reset([own[0], own[0]]);
                items.Clear();
                items.AddRange(own.Take(3));
            }
            if (throughATuple)
            {
                using var pairs = source.ObserveSelect(each => ValueTuple.Create(each, 1));
                PlayOver(pairs);
            }
            else
                PlayOver(source);
        }
        Assert.IsFalse(own.Any(each => each.Disposals != 0), "an object of the consumer's own was disposed of");
        Assert.IsTrue(reports.IsEmpty, reports.FirstOrDefault());
    }

    /// <summary>
    /// Random changes on two threads while a third applies them to the view and reads it: nothing it shows is ever disposed of, it ends holding what its source does, and once all are let go of each value made has been disposed of exactly once
    /// </summary>
    [TestMethod]
    [DataRow("graph", "context")]
    [DataRow("graph", "callback")]
    [DataRow("apart", "context")]
    [DataRow("apart", "callback")]
    [DataRow("direct", "context")]
    [DataRow("direct", "callback")]
    public void AViewShowsNoDisposedValueUnderChangesOnSeveralThreads(string mode, string kind)
    {
        for (var seed = 1; seed <= 4; ++seed)
        {
            var reports = new ConcurrentQueue<string>();
            var all = new ConcurrentQueue<Made>();
            Item[] pool = [.. Enumerable.Range(0, 6).Select(number => new Item(((char)('a' + number)).ToString()))];
            var items = new ObservableRangeCollection<Item>(pool.Take(3));
            var gate = new Gate();
            var isOver = false;
            using (var source = Observer(mode, reports).ObserveReadOnlyList(items))
            using (var made = source.ObserveSelect(item => ValueTuple.Create(Made.Of(all, item.Name + item.Rank), item.Name)))
            using (var view = View(made, kind, gate))
            {
                Thread Running(Action<Random> act, int number)
                {
                    var random = new Random(seed * 10 + number);
                    var thread = new Thread(() =>
                    {
                        try
                        {
                            while (!Volatile.Read(ref isOver))
                                act(random);
                        }
                        catch (Exception ex)
                        {
                            reports.Enqueue(ex.ToString());
                        }
                    })
                    {
                        IsBackground = true
                    };
                    thread.Start();
                    return thread;
                }
                Thread[] threads =
                [
                    Running(random =>
                    {
                        var item = pool[random.Next(pool.Length)];
                        switch (random.Next(6))
                        {
                            case 0:
                            case 1:
                                if (items.Count < 8)
                                    items.Insert(random.Next(items.Count + 1), item);
                                break;
                            case 2:
                                items.Remove(item);
                                break;
                            case 3:
                                if (items.Count > 0)
                                    items[random.Next(items.Count)] = item;
                                break;
                            case 4:
                                if (items.Count > 1)
                                    items.Move(0, items.Count - 1);
                                break;
                            default:
                                items.Reset(pool.Where(_ => random.Next(2) == 0).ToList());
                                break;
                        }
                    }, 0),
                    Running(random => ++pool[random.Next(pool.Length)].Rank, 1),
                    Running(random =>
                    {
                        gate.Pump();
                        lock (gate)
                            if (view.Any(pair => pair.Item1.Disposals != 0))
                                reports.Enqueue("the view shows a disposed value");
                    }, 2)
                ];
                Thread.Sleep(250);
                Volatile.Write(ref isOver, true);
                foreach (var thread in threads)
                    Assert.IsTrue(thread.Join(bound), "a thread never ended");
                gate.Open();
                Until(() =>
                {
                    lock (gate)
                        return view.SequenceEqual(made);
                }, "the view never came to hold what its source does");
                Assert.IsTrue(reports.IsEmpty, $"seed {seed}: {reports.FirstOrDefault()}");
            }
            lock (gate)
                Assert.AreEqual(string.Empty, Unsettled(all), $"seed {seed}");
        }
    }
}
