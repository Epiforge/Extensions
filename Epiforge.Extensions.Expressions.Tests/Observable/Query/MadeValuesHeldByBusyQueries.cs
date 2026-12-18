namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A value a projection makes is disposed of only once every query holding it has taken the change which lets go of it and announced it for the last time, though another thread has that query's turn as the change is made; and it is disposed of once
/// </summary>
[TestClass]
public class MadeValuesHeldByBusyQueries
{
    /// <summary>
    /// What was done with made values once they had been disposed of, and how many times each was
    /// </summary>
    public sealed class World
    {
        readonly List<string> breaches = [];
        readonly List<Made> made = [];

        public void Breach(string what)
        {
            lock (breaches)
                breaches.Add(what);
        }

        public void Make(Made value)
        {
            lock (made)
                made.Add(value);
        }

        public void AssertHeldTo(params Made[] live)
        {
            lock (breaches)
                Assert.AreEqual(0, breaches.Count, string.Join(Environment.NewLine, breaches));
            lock (made)
            {
                Assert.IsTrue(made.Count > 0, "nothing was made");
                foreach (var value in made)
                    Assert.AreEqual(live.Any(one => ReferenceEquals(one, value)) ? 0 : 1, value.Disposals, $"{value} was not disposed of as many times as it was to be");
            }
        }
    }

    /// <summary>
    /// What a value is made from, which announces its contents as changing with its size, so that a value made from it is made again
    /// </summary>
    public sealed class Part(World world, string label, int size) :
        IEnumerable<int>,
        INotifyCollectionChanged,
        INotifyPropertyChanged
    {
        int size = size;

        public string Label { get; } = label;

        public Action? Reading { get; set; }

        public int Size
        {
            get
            {
                Reading?.Invoke();
                return Volatile.Read(ref size);
            }
            set
            {
                Volatile.Write(ref size, value);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
            }
        }

        public World World { get; } = world;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public event PropertyChangedEventHandler? PropertyChanged;

        public IEnumerator<int> GetEnumerator()
        {
            yield return Size;
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    public sealed class Made :
        IDisposable
    {
        public Made(Part part)
        {
            world = part.World;
            label = part.Label;
            size = part.Size;
            world.Make(this);
        }

        int disposals;
        readonly string label;
        readonly int size;
        readonly World world;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public int Size
        {
            get
            {
                Use("read");
                return size;
            }
        }

        public void Dispose()
        {
            if (LibraryLocks.AreHeld && Environment.StackTrace is var trace && (trace.Contains(".DisposeOfHeld(", StringComparison.Ordinal) || trace.Contains(".EndOpenDeferral(", StringComparison.Ordinal)))
                world.Breach($"{this}, whose disposal was held back, was disposed of under a lock of the library");
            Interlocked.Increment(ref disposals);
        }

        public override string ToString() =>
            $"{label}:{size}";

        public void Use(string how)
        {
            if (Disposals != 0)
                world.Breach($"{this} was {how} once disposed of{Environment.NewLine}{Environment.StackTrace}");
        }
    }

    static CollectionObserver Observer()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        return new(new ExpressionObserver(options));
    }

    static IEnumerable Over(string kind, IObservableCollectionQuery<Made> made, Part gate) =>
        kind switch
        {
            "Where" => made.ObserveWhere(value => value.Size > gate.Size),
            "Select" => made.ObserveSelect(value => new KeyValuePair<Made, bool>(value, value.Size > gate.Size)),
            "OrderBy" => made.ObserveOrderBy(value => value.Size * (gate.Size > 2 ? -1 : 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    static Made? Within(object? held) =>
        held switch
        {
            Made made => made,
            KeyValuePair<Made, bool> pair => pair.Key,
            _ => null
        };

    static void Use(IEnumerable? many, string how)
    {
        foreach (var held in many ?? Array.Empty<object>())
            Within(held)?.Use(how);
    }

    static void Run(params Action[] actions)
    {
        var threads = actions.Select(action => new Thread(() => action()) { IsBackground = true }).ToArray();
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            Assert.IsTrue(thread.Join(20000), "a thread did not end");
    }

    public static IEnumerable<object[]> Rows =>
        from kind in new[] { "Where", "Select", "OrderBy" }
        from change in new[] { "made again", "removed", "reset", "made again twice", "removed, the query disposed of", "all disposed of" }
        from through in new[] { "nothing", "Where", "Skip" }
        select new object[] { kind, change, through };

    /// <remarks>
    /// Where the query reads the projection through another, the changing thread takes the change of that one before handing its own on
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AQueryAnnouncingAsAnotherThreadLetsGoOfWhatItHolds(string kind, string change, string through)
    {
        var world = new World();
        var observer = Observer();
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var gate = new Part(world, "gate", 0);
        var source = new ObservableRangeCollection<Part>(parts);
        using var root = observer.ObserveReadOnlyList(source);
        var made = root.ObserveSelect(part => new Made(part));
        ElementObservation.AssertObserves(made, true);
        var between = through switch { "Where" => made.ObserveWhere(value => value.Size > -1), "Skip" => made.ObserveSkip(0), _ => null };
        var query = Over(kind, between ?? made, gate);
        using var announcing = new ManualResetEventSlim();
        using var changed = new ManualResetEventSlim();
        var returned = false;
        var announcements = 0;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            if (Interlocked.Increment(ref announcements) == 1)
            {
                announcing.Set();
                returned = changed.Wait(10000);
            }
            Use(e.OldItems, "announced as let go of");
            Use(e.NewItems, "announced as taken");
            if (e.Action is NotifyCollectionChangedAction.Reset || Volatile.Read(ref announcements) == 1)
                Use(query, "held");
        };
        Run(() => gate.Size = 3, () =>
        {
            announcing.Wait(10000);
            switch (change)
            {
                case "made again":
                    parts[1].Size = 7;
                    break;
                case "made again twice":
                    parts[1].Size = 7;
                    parts[1].Size = 8;
                    break;
                case "removed":
                    source.RemoveAt(1);
                    break;
                case "removed, the query disposed of":
                    ((IDisposable)query).Dispose();
                    source.RemoveAt(1);
                    break;
                case "reset":
                    source.Reset([parts[0]]);
                    break;
                default:
                    ((IDisposable)query).Dispose();
                    between?.Dispose();
                    made.Dispose();
                    break;
            }
            changed.Set();
        });
        Assert.IsTrue(announcements > 0, "the query announced nothing");
        Assert.IsTrue(returned, "the thread which made the change waited for the query");
        if (change is "all disposed of")
        {
            world.AssertHeldTo();
            return;
        }
        if (change is not "removed, the query disposed of")
            Use(query, "held at rest");
        Assert.AreEqual(change switch { "removed" or "reset" or "removed, the query disposed of" => "a:1", "made again" => "a:1,b:7", _ => "a:1,b:8" }, string.Join(",", made));
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        between?.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// A query reading another, each with its turn had by a thread of its own as a third lets go of what both hold, takes the change only once the other has, and holds the value until then
    /// </summary>
    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AQueryAnnouncingAsTheQueryItReadsComesToTheChange(string kind)
    {
        var world = new World();
        var observer = Observer();
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var gate = new Part(world, "gate", 0);
        var middleGate = new Part(world, "middle gate", 0);
        var source = new ObservableRangeCollection<Part>(parts);
        using var root = observer.ObserveReadOnlyList(source);
        var made = root.ObserveSelect(part => new Made(part));
        var middle = made.ObserveWhere(value => value.Size > middleGate.Size);
        var query = Over(kind, middle, gate);
        using var middleAnnouncing = new ManualResetEventSlim();
        using var announcing = new ManualResetEventSlim();
        using var changed = new ManualResetEventSlim();
        using var middleEnded = new ManualResetEventSlim();
        var middleAnnouncements = 0;
        var announcements = 0;
        var returned = false;
        var middleReturned = false;
        ((INotifyCollectionChanged)middle).CollectionChanged += (_, _) =>
        {
            if (Interlocked.Increment(ref middleAnnouncements) != 1)
                return;
            middleAnnouncing.Set();
            returned = changed.Wait(10000);
        };
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            if (Interlocked.Increment(ref announcements) == 1)
            {
                announcing.Set();
                middleReturned = middleEnded.Wait(10000);
                Use(query, "held");
            }
            Use(e.OldItems, "announced as let go of");
            Use(e.NewItems, "announced as taken");
        };
        Run(() => gate.Size = 3, () =>
        {
            announcing.Wait(10000);
            middleGate.Size = 2;
            middleEnded.Set();
        }, () =>
        {
            middleAnnouncing.Wait(10000);
            source.RemoveAt(1);
            changed.Set();
        });
        Assert.IsTrue(returned && middleReturned, "a thread waited for a query another had the turn of");
        Assert.AreEqual(0, query.Cast<object>().Count());
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        middle.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AQueryBeingBuiltAsAnotherThreadLetsGoOfWhatItHolds(string kind)
    {
        var world = new World();
        var observer = Observer();
        var parts = new[] { new Part(world, "a", 1), new Part(world, "b", 5) };
        var gate = new Part(world, "gate", 0);
        using var root = observer.ObserveReadOnlyList(new ObservableRangeCollection<Part>(parts));
        var made = root.ObserveSelect(part => new Made(part));
        var reads = 0;
        var returned = false;
        gate.Reading = () =>
        {
            if (Interlocked.Increment(ref reads) != 1)
                return;
            var changing = new Thread(() => parts[1].Size = 7) { IsBackground = true };
            changing.Start();
            returned = changing.Join(10000);
        };
        var query = Over(kind, made, gate);
        Assert.IsTrue(returned, "the thread which made the change waited for the query");
        Use(query, "held at rest");
        CollectionAssert.AreEquivalent(made.Where(value => kind != "Where" || value.Size > 0).ToList(), query.Cast<object>().Select(Within).ToList());
        ((IDisposable)query).Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void AQueryReadByAnotherChangedByManyThreadsHoldsNothingDisposedOf(string kind)
    {
        const int writers = 4;
        const int changes = 400;
        var world = new World();
        var observer = Observer();
        var parts = Enumerable.Range(0, 6).Select(i => new Part(world, $"p{i}", i)).ToArray();
        var gate = new Part(world, "gate", 2);
        var source = new ObservableRangeCollection<Part>(parts);
        using var root = observer.ObserveReadOnlyList(source);
        var made = root.ObserveSelect(part => new Made(part));
        var query = Over(kind, made, gate);
        var last = Over("Select", made.ObserveWhere(value => value.Size % 2 == 0), gate);
        foreach (var read in new[] { query, last })
            ((INotifyCollectionChanged)read).CollectionChanged += (_, e) =>
            {
                Use(e.OldItems, "announced as let go of");
                Use(e.NewItems, "announced as taken");
            };
        Run([.. Enumerable.Range(0, writers).Select(number => (Action)(() =>
        {
            var random = new Random(number);
            for (var i = 0; i < changes; ++i)
                if (number == 0 && i % 4 == 0)
                {
                    var at = random.Next(source.Count);
                    var part = source[at];
                    source.RemoveAt(at);
                    source.Insert(random.Next(source.Count + 1), part);
                }
                else if (random.Next(5) == 0)
                    gate.Size = random.Next(6);
                else
                    parts[random.Next(parts.Length)].Size = random.Next(10);
        }))]);
        world.AssertHeldTo([.. made]);
        ((IDisposable)query).Dispose();
        ((IDisposable)last).Dispose();
        made.Dispose();
    }
}
