namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

/// <summary>
/// A value the library made is disposed of only once no query can hold it, and once, where it is made by a method which hands out an instance it handed out before, is told of once the locks its change was made under are let go of, or is let go of as a thread which came before the library had a reason to count it is busy, whether the queries are of one observer or of several
/// </summary>
[TestClass]
public partial class MadeValuesComeByInOtherWays
{
    /// <summary>
    /// Hands out the open value of each label, opening one where there is none
    /// </summary>
    public sealed class Pool
    {
        readonly Dictionary<string, Made> open = [];

        public Made Get(Part part)
        {
            lock (open)
            {
                if (!open.TryGetValue(part.Label, out var made) || made.Disposals != 0)
                    open[part.Label] = made = new(part);
                return made;
            }
        }
    }

    public sealed class Box(IEnumerable<Made> value) :
        INotifyPropertyChanged
    {
        IEnumerable<Made> value = value;

        public IEnumerable<Made> Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class AtOnce :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static readonly string[] modes = ["direct", "accelerated", "graph"];

    static CollectionObserver Observer(World world, string mode)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        options.AddMethodReturnValueDisposal(typeof(Pool).GetMethod(nameof(Pool.Get))!);
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) => Reported(world, e);
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) => Reported(world, e);
        return observer;
    }

    static void UseAnnounced(IEnumerable query) =>
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            Use(e.OldItems, "announced as let go of");
            Use(e.NewItems, "announced as taken");
            Use(query, "held as it was announced");
        };

    static IEnumerable<object[]> HandedOutAgain =>
        from mode in modes from how in new[] { "apart", "within a handler", "as one reset", "by another element", "by another observer" } select new object[] { mode, how };

    [TestMethod]
    [DynamicData(nameof(HandedOutAgain))]
    public void AValueHandedOutAgain(string mode, string how)
    {
        var world = new World();
        var pool = new Pool();
        var observer = Observer(world, mode);
        var part = new Part(world, "v", 5);
        var trigger = new Part(world, "trigger", 0);
        var source = new ObservableRangeCollection<Part>([part]);
        var made = observer.ObserveReadOnlyList(source).ObserveSelect(each => pool.Get(each));
        var kept = made.ObserveWhere(value => value.Size > 2);
        var others = new ObservableRangeCollection<Part>(how is "by another observer" ? [part] : []);
        var other = Observer(world, mode).ObserveReadOnlyList(others).ObserveSelect(each => pool.Get(each));
        var triggered = observer.ObserveReadOnlyList(new ObservableRangeCollection<Part>([trigger])).ObserveSelect(each => each.Size);
        UseAnnounced(made);
        UseAnnounced(kept);
        UseAnnounced(other);
        void Again()
        {
            source.RemoveAt(0);
            source.Add(part);
        }
        switch (how)
        {
            case "apart":
                Again();
                break;
            case "within a handler":
                triggered.CollectionChanged += (_, _) => Again();
                trigger.Size = 1;
                break;
            case "as one reset":
                source.Reset([part]);
                break;
            case "by another element":
                source.Add(new(world, "v", 6));
                source.RemoveAt(0);
                break;
            default:
                source.RemoveAt(0);
                break;
        }
        Use(made, "held at rest");
        Use(kept, "held at rest");
        Use(other, "held at rest");
        world.AssertHeldTo([.. made, .. other]);
        triggered.Dispose();
        kept.Dispose();
        made.Dispose();
        world.AssertHeldTo([.. other]);
        other.Dispose();
        world.AssertHeldTo();
    }

    static IEnumerable<object[]> Synchronizing =>
        from mode in modes from kind in new[] { "SyncRoot", "SyncCallback", "SyncContext" } from read in new[] { false, true } where !read || kind is not "SyncContext" select new object[] { mode, kind, read };

    /// <remarks>
    /// Such a query applies a change once the thread making it holds no change lock; where another thread reads it under the lock it is to be applied under, it waits for that thread, which reads what the query has yet to let go of
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Synchronizing))]
    public void AValueAQueryAppliesTheLeavingOfLater(string mode, string kind, bool isRead)
    {
        var world = new World();
        var source = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "v", 5)]);
        var made = Observer(world, mode).ObserveReadOnlyList(source).ObserveSelect(part => new Made(part));
        var root = new object();
        var applied = kind switch
        {
            "SyncRoot" => made.ObserveUsingSyncRoot(root),
            "SyncCallback" => made.ObserveUsingSynchronizationCallback(root, (_, context, access, _) =>
            {
                lock (context)
                    access();
            }),
            _ => made.ObserveUsingSynchronizationContext(new AtOnce())
        };
        UseAnnounced(applied);
        if (!isRead)
            Begun(() => source.RemoveAt(1))();
        else
        {
            Action changing;
            lock (root)
            {
                Thread? changer = null;
                changing = Begun(() =>
                {
                    Volatile.Write(ref changer, Thread.CurrentThread);
                    source.RemoveAt(1);
                });
                Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref changer) is { } thread && (thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, bound));
                Use(applied, "held under its lock");
            }
            changing();
        }
        Use(applied, "held at rest");
        world.AssertHeldTo([.. made]);
        applied.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    static IEnumerable<object[]> ComeUpon =>
        from how in new[] { "the first made", "the first made by a query come to be read", "made by a query of another observer come to be read" } select new object[] { how };

    /// <remarks>
    /// Only a query observing its elements itself is busy with no lock held, so only as one is can another thread make the value and let go of it. The busy thread was there before the value, or the observer it was made by, had anything to do with the query it is busy with
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(ComeUpon))]
    public void AValueMadeAsAReaderIsBusy(string how)
    {
        const string mode = "direct";
        var world = new World();
        var observer = Observer(world, mode);
        var gate = new Part(world, "gate", 0);
        var isFirst = how is "the first made";
        var parts = new ObservableRangeCollection<Part>(isFirst ? [new(world, "a", 1)] : [new(world, "v", 5)]);
        var maker = how is "made by a query of another observer come to be read" ? Observer(world, mode) : observer;
        var box = new Box([new Made(new(new World(), "before", 1))]);
        IObservableCollectionQuery<Made>? made = null;
        IObservableCollectionQuery<Made> making() =>
            maker.ObserveReadOnlyList(parts).ObserveSelect(part => part.Size > 3 ? new Made(part) : null!);
        if (how is not "the first made by a query come to be read")
            made = making();
        var read = isFirst ? made! : observer.ObserveReadOnlyList(new ObservableRangeCollection<Box>([box])).ObserveSelectMany(each => each.Value);
        var query = read.ObserveSelect(value => new KeyValuePair<Made, bool>(value, gate.Size > 2));
        var (announcing, goOn) = HoldFirstAnnouncement(query);
        var reading = Begun(() => gate.Size = 3);
        Assert.IsTrue(announcing.Wait(bound));
        Begun(() =>
        {
            if (isFirst)
                parts.Add(new(world, "v", 5));
            else
            {
                made ??= making();
                box.Value = made;
            }
        })();
        Begun(() => parts.RemoveAt(parts.Count - 1))();
        goOn.Set();
        reading();
        Use(query, "held at rest");
        world.AssertHeldTo();
        query.Dispose();
        read.Dispose();
        made!.Dispose();
        world.AssertHeldTo();
    }

    static IEnumerable<object[]> Observations =>
        from mode in modes from isOneObserver in new[] { true, false } select new object[] { mode, isOneObserver };

    [TestMethod]
    [DynamicData(nameof(Observations))]
    public void AValueAnObservationMade(string mode, bool isOneObserver)
    {
        var world = new World();
        var first = Observer(world, mode);
        var second = isOneObserver ? first : Observer(world, mode);
        var part = new Part(world, "v", 5);
        var made = first.ExpressionObserver.Observe(each => new Made(each), part);
        var triggers = new ObservableRangeCollection<Part>([new(world, "t", 0), new(world, "u", 0)]);
        var query = second.ObserveReadOnlyList(triggers).ObserveSelect(each => new KeyValuePair<Made, bool>(made.Evaluation.Result!, each.Size > 0));
        var (announcing, goOn) = HoldFirstAnnouncement(query);
        var reading = Begun(() => triggers[1].Size = 1);
        Assert.IsTrue(announcing.Wait(bound));
        var making = Begun(() => part.Size = 7);
        Thread.Sleep(100);
        goOn.Set();
        reading();
        making();
        Use(query, "held at rest");
        world.AssertHeldTo(made.Evaluation.Result!);
        query.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }
}
