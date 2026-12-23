namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An observation which reads through a structure announcing changes, boxed afresh each time it is read, keeps the subscription it has while the structure is equal to the one subscribed to, and a change is told once to each observation there was as it was announced, wherever what they read through moves while they are told
/// </summary>
/// <remarks>
/// Each row runs on a thread of its own, which has so long to finish; a getter read far more often after one change than any row needs never returns, so that a row which fails leaves a thread waiting rather than one taking up a processor
/// </remarks>
[TestClass]
[DoNotParallelize]
public class LinksBoxedAfresh
{
    const int readsAllowed = 200_000;
    static readonly TimeSpan bound = TimeSpan.FromSeconds(20);

    public sealed class Cell(int rank)
    {
        int adds;
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        int reads;
        int removes;
        int stamp;

        public int Adds =>
            Volatile.Read(ref adds);

        public bool EqualityThrows { get; set; }

        public int Rank
        {
            get
            {
                if (Interlocked.Increment(ref reads) > readsAllowed)
                    Thread.Sleep(Timeout.Infinite);
                return Volatile.Read(ref rank);
            }
        }

        public int Removes =>
            Volatile.Read(ref removes);

        public int NextStamp() =>
            Interlocked.Increment(ref stamp);

        public void Add(PropertyChangedEventHandler? handler)
        {
            Interlocked.Increment(ref adds);
            lock (this)
                handlers += handler;
        }

        public void Remove(PropertyChangedEventHandler? handler)
        {
            Interlocked.Increment(ref removes);
            lock (this)
                handlers -= handler;
        }

        public void Set(int value)
        {
            Volatile.Write(ref reads, 0);
            Volatile.Write(ref rank, value);
            Volatile.Read(ref handlers)?.Invoke(null, new PropertyChangedEventArgs(nameof(Rank)));
        }
    }

    public interface IRanked
    {
        int Note { get; }

        int Rank { get; }
    }

    /// <summary>
    /// A structure equal to another over the same cell
    /// </summary>
    public readonly struct Gauge(Cell cell) :
        INotifyPropertyChanged,
        IRanked,
        IEquatable<Gauge>
    {
        readonly Cell cell = cell;

        public int Note =>
            0;

        public int Rank =>
            cell.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => cell.Add(value);
            remove => cell.Remove(value);
        }

        public bool Equals(Gauge other) =>
            cell is { EqualityThrows: true } ? throw new InvalidOperationException("the equality throws") : ReferenceEquals(cell, other.cell);

        public override bool Equals(object? obj) =>
            obj is Gauge other && Equals(other);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(cell);
    }

    /// <summary>
    /// A structure with the equality every structure has
    /// </summary>
    public readonly struct Plain(Cell cell) :
        INotifyPropertyChanged,
        IRanked
    {
        readonly Cell cell = cell;

        public int Note =>
            0;

        public int Rank =>
            cell.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => cell.Add(value);
            remove => cell.Remove(value);
        }
    }

    /// <summary>
    /// A structure whose equality leaves out the note it carries
    /// </summary>
    public readonly struct Noted(Cell cell, int note) :
        INotifyPropertyChanged,
        IRanked,
        IEquatable<Noted>
    {
        readonly Cell cell = cell;

        public int Note { get; } = note;

        public int Rank =>
            cell.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => cell.Add(value);
            remove => cell.Remove(value);
        }

        public bool Equals(Noted other) =>
            ReferenceEquals(cell, other.cell);

        public override bool Equals(object? obj) =>
            obj is Noted other && Equals(other);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(cell);
    }

    /// <summary>
    /// A structure equal to those within one of it, so that it can differ from the one subscribed to and yet be equal to the one the registration was made with
    /// </summary>
    public readonly struct Near(Cell cell, int place) :
        INotifyPropertyChanged,
        IRanked,
        IEquatable<Near>
    {
        readonly Cell cell = cell;
        readonly int place = place;

        public int Note =>
            0;

        public int Rank =>
            cell.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => cell.Add(value);
            remove => cell.Remove(value);
        }

        public bool Equals(Near other) =>
            ReferenceEquals(cell, other.cell) && Math.Abs(place - other.place) <= 1;

        public override bool Equals(object? obj) =>
            obj is Near other && Equals(other);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(cell);
    }

    public sealed class Item(Func<IRanked> link) :
        INotifyPropertyChanged
    {
        Func<IRanked> link = link;

        public IRanked Link =>
            Volatile.Read(ref link)();

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Lead(Func<IRanked> to)
        {
            Volatile.Write(ref link, to);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Link)));
        }
    }

    static void WithinTheBound(Action row)
    {
        ExceptionDispatchInfo? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                row();
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        })
        { IsBackground = true };
        thread.Start();
        Assert.IsTrue(thread.Join(bound), "the change never finished being told");
        thrown?.Throw();
    }

    static CollectionObserver Observer(bool accelerated) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated }));

    static object Hidden(object holder, string field) =>
        holder.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(holder)!;

    static string Held(IEnumerable<int> values) =>
        string.Join(",", values);

    static void FollowsEachChange<T>(bool accelerated, Expression<Func<T, int>> selector, Func<Cell, T> make)
    {
        var a = new Cell(1);
        var b = new Cell(2);
        var adds = 0;
        using (var source = Observer(accelerated).ObserveReadOnlyList(new ObservableCollection<T>([make(a), make(b), make(a)])))
        using (var query = source.ObserveSelect(selector))
        {
            Assert.AreEqual("1,2,1", Held(query));
            adds = a.Adds;
            for (var rank = 5; rank < 9; ++rank)
            {
                a.Set(rank);
                Assert.AreEqual($"{rank},2,{rank}", Held(query));
            }
            Assert.AreEqual(adds, a.Adds, "handlers were added again though every link stayed the same");
        }
        Assert.AreEqual(a.Adds, a.Removes, "a handler was left behind");
        Assert.AreEqual(b.Adds, b.Removes, "a handler was left behind");
    }

    [TestMethod]
    [DataRow("nullable", false)]
    [DataRow("nullable", true)]
    [DataRow("nullable without an equality of its own", false)]
    [DataRow("nullable without an equality of its own", true)]
    [DataRow("structure", false)]
    [DataRow("structure", true)]
    [DataRow("member of a class", false)]
    [DataRow("member of a class", true)]
    public void AChangeOfWhatSeveralObservationsReadThroughABoxFinishes(string kind, bool accelerated) =>
        WithinTheBound(() =>
        {
            switch (kind)
            {
                case "nullable":
                    FollowsEachChange<Gauge?>(accelerated, gauge => ((IRanked)gauge!).Rank, cell => new Gauge(cell));
                    break;
                case "nullable without an equality of its own":
                    FollowsEachChange<Plain?>(accelerated, plain => ((IRanked)plain!).Rank, cell => new Plain(cell));
                    break;
                case "structure":
                    FollowsEachChange<Gauge>(accelerated, gauge => ((IRanked)gauge).Rank, cell => new Gauge(cell));
                    break;
                default:
                    FollowsEachChange<Item>(accelerated, item => item.Link.Rank, cell => new Item(() => new Gauge(cell)));
                    break;
            }
        });

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHandlerIsNotAddedAgainWhileTheLinkBoxedAfreshIsEqual(bool accelerated) =>
        WithinTheBound(() =>
        {
            var cell = new Cell(1);
            var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated });
            using (var observation = observer.Observe((Gauge? gauge) => ((IRanked)gauge!).Rank, new Gauge(cell)))
            {
                for (var rank = 2; rank < 6; ++rank)
                {
                    cell.Set(rank);
                    Assert.AreEqual(rank, observation.Evaluation.Result);
                }
                Assert.AreEqual(1, cell.Adds, "the handler was added again");
            }
            Assert.AreEqual(1, cell.Removes);
        });

    /// <summary>
    /// The value shown carries what the structure read last carries, though its equality leaves that out
    /// </summary>
    [TestMethod]
    public void WhatAnEqualStructureCarriesBesidesIsRead() =>
        WithinTheBound(() =>
        {
            var cell = new Cell(1);
            var items = Enumerable.Range(0, 3).Select(_ => new Item(() => new Noted(cell, cell.NextStamp()))).ToArray();
            using var source = Observer(true).ObserveReadOnlyList(new ObservableCollection<Item>(items));
            using var ranks = source.ObserveSelect(item => item.Link.Rank);
            using var notes = source.ObserveSelect(item => item.Link.Note + item.Link.Rank * 0);
            for (var rank = 2; rank < 5; ++rank)
            {
                cell.Set(rank);
                Assert.AreEqual($"{rank},{rank},{rank}", Held(ranks));
            }
            for (var note = 1000; note < 4000; note += 1000)
            {
                var carried = note;
                items[1].Lead(() => new Noted(cell, carried));
                Assert.AreEqual(note, notes[1]);
            }
        });

    /// <summary>
    /// What each observation reads through differs from what it subscribed to at each change, yet is equal to what the registration was made with, so that each moves behind the others as it is told
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeFinishesThoughEachObservationMovesBehindTheOthersAsItIsTold(bool accelerated) =>
        WithinTheBound(() =>
        {
            var cell = new Cell(1);
            var places = new int[2];
            var items = Enumerable.Range(0, 2).Select(index => new Item(() => new Near(cell, places[index] % 4 < 2 ? 0 : 2))).ToArray();
            var fixedItem = new Item(() => new Near(cell, 1));
            using var source = Observer(accelerated).ObserveReadOnlyList(new ObservableCollection<Item>([fixedItem, .. items]));
            using var query = source.ObserveSelect(item => item.Link.Rank);
            for (var i = 0; i < 2; ++i)
            {
                var index = i;
                items[i].Lead(() => new Near(cell, places[index]++ / 2 % 2 * 2));
            }
            for (var rank = 2; rank < 5; ++rank)
            {
                cell.Set(rank);
                Assert.AreEqual($"{rank},{rank},{rank}", Held(query));
            }
        });

    /// <summary>
    /// A consumer told of each observation's change leads its item elsewhere and back, which puts it behind the others in what is being told
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeFinishesThoughAConsumerLeadsEachItemAwayAndBack(bool accelerated) =>
        WithinTheBound(() =>
        {
            var cell = new Cell(1);
            var elsewhere = new Cell(0);
            var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated });
            var items = Enumerable.Range(0, 3).Select(_ => new Item(() => new Gauge(cell))).ToArray();
            var observations = items.Select(item => observer.Observe((Item read) => read.Link.Rank, item)).ToArray();
            var leading = false;
            for (var i = 0; i < items.Length; ++i)
            {
                var item = items[i];
                observations[i].PropertyChanged += (sender, e) =>
                {
                    if (leading)
                        return;
                    leading = true;
                    item.Lead(() => new Gauge(elsewhere));
                    item.Lead(() => new Gauge(cell));
                    leading = false;
                };
            }
            for (var rank = 2; rank < 5; ++rank)
            {
                cell.Set(rank);
                Assert.AreEqual($"{rank},{rank},{rank}", Held(observations.Select(observation => observation.Evaluation.Result)));
            }
            foreach (var observation in observations)
                observation.Dispose();
            Assert.AreEqual(cell.Adds, cell.Removes);
        });

    /// <summary>
    /// What the equality of a structure read through throws is the fault of each observation asking it, for as long as it lives, and of no other
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void WhatTheEqualityOfALinkThrowsIsHeldAsTheFault(int count) =>
        WithinTheBound(() =>
        {
            var cell = new Cell(1);
            var other = new Cell(2);
            var observer = new ExpressionObserver();
            var observations = Enumerable.Range(0, count + 1).Select(index => observer.Observe((Item item) => item.Link.Rank, new Item(() => new Gauge(index == count ? other : cell)))).ToArray();
            cell.EqualityThrows = true;
            cell.Set(3);
            other.Set(4);
            for (var i = 0; i < count; ++i)
                Assert.IsInstanceOfType<InvalidOperationException>(observations[i].Evaluation.Fault, $"observation {i} holds {observations[i].Evaluation}");
            Assert.AreEqual((null, 4), observations[count].Evaluation);
            cell.EqualityThrows = false;
            cell.Set(5);
            for (var i = 0; i < count; ++i)
                Assert.IsInstanceOfType<InvalidOperationException>(observations[i].Evaluation.Fault);
            foreach (var observation in observations)
                observation.Dispose();
            Assert.AreEqual(cell.Adds, cell.Removes, "a handler was left behind");
        });

    /// <summary>
    /// Each observation there was as a change was announced is told of it once, though every one of them is led away and back as it is told
    /// </summary>
    [TestMethod]
    public void EachObservationThereWasIsToldOnceThoughEachIsLedAwayAndBack() =>
        WithinTheBound(() =>
        {
            var cell = new Cell(1);
            var elsewhere = new Cell(0);
            var observer = new ExpressionObserver();
            var items = Enumerable.Range(0, 4).Select(_ => new Item(() => new Gauge(cell))).ToArray();
            var observations = items.Select(item => observer.Observe((Item read) => read.Link.Rank, item)).ToList();
            var leading = false;
            for (var i = 0; i < items.Length; ++i)
            {
                var item = items[i];
                observations[i].PropertyChanged += (sender, e) =>
                {
                    if (leading)
                        return;
                    leading = true;
                    item.Lead(() => new Gauge(elsewhere));
                    item.Lead(() => new Gauge(cell));
                    leading = false;
                };
            }
            var joined = false;
            observations[1].PropertyChanged += (sender, e) =>
            {
                if (joined)
                    return;
                joined = true;
                observations.Add(observer.Observe((Item read) => read.Link.Rank, new Item(() => new Gauge(cell))));
            };
            var notifying = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams", true)!.GetField("Notifying", BindingFlags.Static | BindingFlags.NonPublic)!;
            var told = new List<object>();
            var thread = Environment.CurrentManagedThreadId;
            notifying.SetValue(null, (Action<object>)(notified =>
            {
                if (Environment.CurrentManagedThreadId == thread)
                    told.Add(notified);
            }));
            try
            {
                for (var rank = 2; rank < 5; ++rank)
                {
                    told.Clear();
                    var there = observations.Count;
                    cell.Set(rank);
                    Assert.AreEqual(there, told.Count, $"{told.Count} were told of a change {there} observations were there for");
                    Assert.AreEqual(there, told.Distinct().Count(), "an observation was told again");
                    Assert.IsTrue(observations.All(observation => observation.Evaluation == (null, rank)), "an observation shows what it read before");
                }
            }
            finally
            {
                notifying.SetValue(null, null);
            }
            Assert.AreEqual(5, observations.Count);
            foreach (var observation in observations)
                observation.Dispose();
            Assert.AreEqual(cell.Adds, cell.Removes);
        });

    /// <summary>
    /// The places by which those there were are told from those attached since are given out again once there is none higher
    /// </summary>
    [TestMethod]
    public void PlacesAreGivenOutAgainOnceThereIsNoneHigher() =>
        WithinTheBound(() =>
        {
            var observer = new ExpressionObserver();
            var cell = new Cell(1);
            var item = new Item(() => new Gauge(cell));
            var observations = new List<IObservableExpression<Item, int>>();
            void observe()
            {
                for (var i = 0; i < 3; ++i)
                    observations.Add(observer.ObserveWithoutOptimization((Item read) => read.Link.Rank, item));
            }
            observe();
            var registrations = (IDictionary)Hidden(Hidden(observer, "DirectSubscriptions"), "registrations");
            var shared = registrations.Values.OfType<object>().Single(registered => registered is not Delegate);
            var lastPlace = shared.GetType().GetField("lastPlace", BindingFlags.Instance | BindingFlags.NonPublic)!;
            lastPlace.SetValue(shared, int.MaxValue - 1);
            observe();
            Assert.IsTrue((int)lastPlace.GetValue(shared)! < 10, "the places were not given out again");
            var next = new Cell(5);
            item.Lead(() => new Gauge(next));
            Assert.AreEqual("5,5,5,5,5,5", Held(observations.Select(observation => observation.Evaluation.Result)));
            foreach (var observation in observations)
                observation.Dispose();
        });

    sealed class World :
        IDisposable
    {
        public World(bool accelerated, int kinds)
        {
            this.kinds = kinds;
            cells = [.. Enumerable.Range(0, 3).Select(index => new Cell(index))];
            items = [.. Enumerable.Range(0, 4).Select(index => new Item(Link(index, index)))];
            present = new([.. items, items[0]]);
            source = Observer(accelerated).ObserveReadOnlyList(present);
            query = source.ObserveSelect(item => item.Link.Rank * 100 + item.Link.Note);
            ((INotifyCollectionChanged)query).CollectionChanged += (sender, e) =>
            {
                if (leading || !leads)
                    return;
                leading = true;
                items[0].Lead(Link(1, 0));
                items[0].Lead(Link(0, 0));
                leading = false;
            };
        }

        readonly Cell[] cells;
        readonly Item[] items;
        readonly int kinds;
        bool leading;
        bool leads;
        readonly ObservableCollection<Item> present;
        readonly IObservableCollectionQuery<int> query;
        readonly IObservableCollectionQuery<Item> source;

        public string Expected =>
            Held(present.Select(item => item.Link.Rank * 100 + item.Link.Note));

        public string Shown =>
            Held(query);

        public void Dispose()
        {
            query.Dispose();
            source.Dispose();
            foreach (var cell in cells)
                Assert.AreEqual(cell.Adds, cell.Removes, "a handler was left behind");
        }

        Func<IRanked> Link(int which, int note)
        {
            var cell = cells[which % cells.Length];
            return (which % kinds) switch
            {
                0 => () => new Gauge(cell),
                1 => () => new Plain(cell),
                _ => () => new Noted(cell, note)
            };
        }

        public void Do(int step, int x, int y)
        {
            leads = y % 3 == 0;
            switch (step)
            {
                case 0:
                case 1:
                case 2:
                    cells[x % cells.Length].Set(y);
                    break;
                case 3:
                case 4:
                    items[x % items.Length].Lead(Link(y, x));
                    break;
                case 5:
                    present.Insert(x % (present.Count + 1), items[y % items.Length]);
                    break;
                default:
                    if (present.Count > 2)
                        present.RemoveAt(x % present.Count);
                    break;
            }
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void WhateverLeadsWhereTheValuesShownAreThoseThereAre(int kinds) =>
        WithinTheBound(() =>
        {
            for (var seed = 0; seed < 100; ++seed)
            {
                var random = new Random(seed);
                using var direct = new World(true, kinds);
                using var graph = new World(false, kinds);
                for (var i = 0; i < 40; ++i)
                {
                    var (step, x, y) = (random.Next(7), random.Next(100), random.Next(100));
                    direct.Do(step, x, y);
                    Assert.AreEqual(direct.Expected, direct.Shown, $"seed {seed}, step {i} ({step}, {x}, {y})");
                    if (kinds == 3)
                        continue;
                    graph.Do(step, x, y);
                    Assert.AreEqual(graph.Shown, direct.Shown, $"unlike the graph: seed {seed}, step {i} ({step}, {x}, {y})");
                }
            }
        });

    /// <summary>
    /// One thread changes what the links lead to while another leads them elsewhere, and once both are done every value shown is the one there is, with no change made after for it to be learned from
    /// </summary>
    [TestMethod]
    public void WhatOneThreadChangesWhileAnotherLeadsElsewhereIsShown() =>
        WithinTheBound(() =>
        {
            for (var round = 0; round < 200; ++round)
            {
                var cells = new[] { new Cell(1), new Cell(2) };
                var observer = new ExpressionObserver();
                var items = Enumerable.Range(0, 4).Select(index => new Item(() => new Gauge(cells[index % 2]))).ToArray();
                var observations = items.Select(item => observer.Observe((Item read) => read.Link.Rank, item)).ToArray();
                Exception? thrown = null;
                using var barrier = new Barrier(2);
                var leading = new Thread(() =>
                {
                    try
                    {
                        barrier.SignalAndWait(bound);
                        for (var i = 0; i < 100; ++i)
                        {
                            var to = cells[i / items.Length % 2];
                            items[i % items.Length].Lead(() => new Gauge(to));
                        }
                    }
                    catch (Exception ex)
                    {
                        thrown = ex;
                    }
                })
                { IsBackground = true };
                leading.Start();
                barrier.SignalAndWait(bound);
                for (var i = 0; i < 100; ++i)
                    cells[i % 2].Set(i + 10);
                Assert.IsTrue(leading.Join(bound), "the leading thread did not finish");
                Assert.IsNull(thrown);
                Assert.AreEqual(Held(items.Select(item => item.Link.Rank)), Held(observations.Select(observation => observation.Evaluation.Result)), $"round {round}");
                foreach (var observation in observations)
                    observation.Dispose();
                foreach (var cell in cells)
                    Assert.AreEqual(cell.Adds, cell.Removes, "a handler was left behind");
            }
        });

    /// <summary>
    /// A structure whose equality leaves out the cell its event is reached by
    /// </summary>
    public readonly struct Named(string name, Cell cell) :
        INotifyPropertyChanged,
        IRanked,
        IEquatable<Named>
    {
        readonly Cell cell = cell;
        readonly string name = name;

        public int Note =>
            0;

        public int Rank =>
            cell.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => cell.Add(value);
            remove => cell.Remove(value);
        }

        public bool Equals(Named other) =>
            name == other.name;

        public override bool Equals(object? obj) =>
            obj is Named other && Equals(other);

        public override int GetHashCode() =>
            17;
    }

    /// <summary>
    /// An observation led to a structure which is equal to the one it is subscribed to, but announces through another cell, hears that cell
    /// </summary>
    [TestMethod]
    public void WhatAnEqualStructureAnnouncesThroughIsHeard() =>
        WithinTheBound(() =>
        {
            var first = new Cell(1);
            var second = new Cell(2);
            var item = new Item(() => new Named("x", first));
            using (var observation = new ExpressionObserver().Observe((Item read) => read.Link.Rank, item))
            {
                item.Lead(() => new Named("x", second));
                Assert.AreEqual(2, observation.Evaluation.Result);
                second.Set(7);
                Assert.AreEqual(7, observation.Evaluation.Result);
                Assert.AreEqual(first.Adds, first.Removes, "the cell led away from is still listened to");
            }
            Assert.AreEqual(second.Adds, second.Removes, "a handler was left behind");
        });
}
