namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

/// <summary>
/// A value an observer made is disposed of only once neither it nor any observer which read it, itself or through another, can hold it, and is disposed of then, however the observers read each other
/// </summary>
[TestClass]
public class MadeValuesReadAcrossObservers
{
    static readonly string[] modes = ["direct", "accelerated", "graph"];

    static CollectionObserver Observer(World world, string mode, bool hearsConstants = false)
    {
        var options = new ExpressionObserverOptions { ConstantExpressionsListenForCollectionChanged = hearsConstants, ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) => Reported(world, e);
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) => Reported(world, e);
        return observer;
    }

    static IEnumerable<object[]> Rings =>
        from mode in modes from count in new[] { 2, 3 } from isLetGoOf in new[] { false, true } select new object[] { mode, count, isLetGoOf };

    /// <summary>
    /// Each observer of a ring reads what the one before it makes, and each disposes of a value as soon as it lets go of it, no other thread being in any call
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Rings))]
    public void ObserversReadingEachOtherInARing(string mode, int count, bool isLetGoOf)
    {
        var world = new World();
        var observers = Enumerable.Range(0, count).Select(_ => Observer(world, mode)).ToArray();
        var sources = observers.Select((_, i) => new ObservableRangeCollection<Part>([new(world, $"{i}a", 1), new(world, $"{i}b", 2)])).ToArray();
        var made = observers.Select((observer, i) => observer.ObserveReadOnlyList(sources[i]).ObserveSelect(part => new Made(part))).ToArray();
        var readers = observers.Select((observer, i) => observer.ObserveReadOnlyList(made[(i + count - 1) % count]).ObserveWhere(value => value.Size > 0)).ToArray();
        if (isLetGoOf)
            foreach (var reader in readers)
                reader.Dispose();
        for (var round = 0; round < 3; ++round)
            for (var i = 0; i < count; ++i)
            {
                sources[i].Insert(0, new(world, $"{i}{round}", 3));
                var leaving = made[i][0];
                sources[i].RemoveAt(0);
                Assert.AreEqual(1, leaving.Disposals, $"what observer {i} let go of in round {round} was not disposed of");
                world.AssertHeldTo([.. made.SelectMany(values => values)]);
            }
        foreach (var query in made.Concat(readers))
            query.Dispose();
        world.AssertHeldTo();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Passing(World world, CollectionObserver lasting, IObservableCollectionQuery<Made> lastingMade, bool isReader)
    {
        var passing = Observer(world, "direct");
        var parts = new ObservableRangeCollection<Part>([new(world, "passing", 5)]);
        using var made = passing.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        using var reading = isReader ? passing.ObserveReadOnlyList(lastingMade) : lasting.ObserveReadOnlyList(made);
        using var larger = reading.ObserveWhere(value => value.Size > 1);
        parts.Add(new(world, "added", 6));
        return new(passing.ExpressionObserver);
    }

    /// <summary>
    /// An observer read once, or which read once, is kept by nothing, and no change costs more for it once it is gone
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObserverWhichReadOrWasReadOnceIsKeptByNothing(bool isReader)
    {
        var world = new World();
        var lasting = Observer(world, "direct");
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 2)]);
        using var root = lasting.ObserveReadOnlyList(parts);
        using var made = root.ObserveSelect(part => new Made(part));
        long changed()
        {
            long change()
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 100; ++i)
                    parts[0].Size = i % 2 * 5;
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            return Enumerable.Range(0, 20).Min(_ => change());
        }
        var alone = changed();
        var passed = Enumerable.Range(0, 200).Select(_ => Passing(world, lasting, made, isReader)).ToArray();
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.AreEqual(0, passed.Count(each => each.IsAlive), "observers are kept alive");
        var after = changed();
        Assert.IsTrue(after <= alone + 100, $"a hundred changes allocate {after} bytes where they allocated {alone}");
        GC.KeepAlive(lasting);
    }

    static IEnumerable<object[]> Concatenations =>
        from mode in modes from isSecond in new[] { true, false } from isList in new[] { true, false } select new object[] { mode, isSecond, isList };

    /// <summary>
    /// A query reading a concatenation of what another observer holds is busy as that observer lets go of a value
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Concatenations))]
    public void AValueAConcatenationOverAnotherObserversQueryHolds(string mode, bool isSecond, bool isList)
    {
        var world = new World();
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
        var gate = new Part(world, "gate", 0);
        var maker = Observer(world, mode);
        var reader = Observer(world, mode);
        var made = maker.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        var own = reader.ObserveReadOnlyList(new ObservableRangeCollection<Made>());
        var others = isList ? reader.ObserveReadOnlyList(made) : made;
        var query = (isSecond ? own.ObserveConcat(others) : others.ObserveConcat(own)).ObserveWhere(value => value.Size > gate.Size);
        var (announcing, goOn) = HoldFirstAnnouncement(query);
        var leaving = made[1];
        var reading = Begun(() => gate.Size = 3);
        Assert.IsTrue(announcing.Wait(bound));
        var letting = Begun(() => parts.RemoveAt(1));
        Thread.Sleep(50);
        Assert.AreEqual(0, leaving.Disposals, "the value was disposed of as a query held it");
        goOn.Set();
        reading();
        letting();
        Use(query, "held at rest");
        world.AssertHeldTo([.. made]);
        query.Dispose();
        own.Dispose();
        if (isList)
            others.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// Reads what a list holds and stays until let go on, as code a consumer's expression calls does
    /// </summary>
    public sealed class Reader :
        IDisposable
    {
        readonly ManualResetEventSlim goOn = new();
        readonly ManualResetEventSlim reading = new();

        public bool IsArmed { get; set; }

        public void Dispose()
        {
            goOn.Dispose();
            reading.Dispose();
        }

        public void GoOn() =>
            goOn.Set();

        public int Read(IReadOnlyList<Made> made, int size)
        {
            if (!IsArmed || made.Count == 0)
                return size;
            IsArmed = false;
            var held = made[0];
            reading.Set();
            goOn.Wait(bound);
            return held.Size + size;
        }

        public void WaitUntilReading() =>
            Assert.IsTrue(reading.Wait(bound), "nothing was read");
    }

    static IEnumerable<object[]> Reads =>
        from mode in modes
        from how in new[] { "an observation built", "a query built", "an observation changed", "a query changed" }
        from isConstant in new[] { false, true }
        from isOneObserver in new[] { true, false }
        select new object[] { mode, how, isConstant, isOneObserver };

    /// <summary>
    /// An evaluation, of something being built or built before, holds a value it read of a query as that query's observer lets go of it
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Reads))]
    public void AValueAnEvaluationReadOfAQuery(string mode, string how, bool isConstant, bool isOneObserver)
    {
        var world = new World();
        using var reader = new Reader();
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 5)]);
        var maker = Observer(world, mode, isConstant);
        var observer = isOneObserver ? maker : Observer(world, mode, isConstant);
        var made = maker.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        var leaving = made[0];
        var cell = new Part(world, "cell", 0);
        Expression<Func<Part, int>> selector = part => reader.Read(made, part.Size);
        if (isConstant)
        {
            var parameter = Expression.Parameter(typeof(Part), "part");
            selector = Expression.Lambda<Func<Part, int>>(Expression.Call(Expression.Constant(reader), typeof(Reader).GetMethod(nameof(Reader.Read))!, Expression.Constant(made, typeof(IReadOnlyList<Made>)), Expression.Property(parameter, nameof(Part.Size))), parameter);
        }
        IDisposable build() =>
            how.StartsWith("a query", StringComparison.Ordinal) ? observer.ObserveReadOnlyList(new ObservableRangeCollection<Part>([cell])).ObserveSelect(selector) : observer.ExpressionObserver.Observe(selector, cell);
        IDisposable? built = null;
        Action evaluating;
        if (how.EndsWith("changed", StringComparison.Ordinal))
        {
            built = build();
            reader.IsArmed = true;
            evaluating = Begun(() => cell.Size = 1);
        }
        else
        {
            reader.IsArmed = true;
            evaluating = Begun(() => built = build());
        }
        reader.WaitUntilReading();
        var letting = Begun(() => parts.RemoveAt(0));
        Thread.Sleep(50);
        Assert.AreEqual(0, leaving.Disposals, "the value was disposed of as an evaluation held it");
        reader.GoOn();
        evaluating();
        letting();
        world.AssertHeldTo();
        built!.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// Several observers come to read another at once, each then busy as that one lets go of what they read
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void ObserversWhichBeginToReadAtOnce(int observers)
    {
        for (var round = 0; round < 100; ++round)
        {
            var world = new World();
            var parts = new ObservableRangeCollection<Part>([new(world, "a", 5)]);
            var made = Observer(world, "direct").ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
            var leaving = made[0];
            var readers = Enumerable.Range(0, observers).Select(_ => Observer(world, "direct")).ToArray();
            using var beginning = new Barrier(5);
            using var reading = new CountdownEvent(4);
            using var goOn = new ManualResetEventSlim();
            var joins = Enumerable.Range(0, 4).Select(i =>
            {
                var part = new Part(world, $"{i}", 1);
                return Begun(() =>
                {
                    var isRead = false;
                    Func<int> read = () =>
                    {
                        if (isRead)
                            return 0;
                        isRead = true;
                        var held = made[0];
                        reading.Signal();
                        goOn.Wait(bound);
                        return held.Size;
                    };
                    beginning.SignalAndWait(bound);
                    using var observation = readers[i % observers].ExpressionObserver.Observe(each => each.Size + Invoked(read), part);
                });
            }).ToArray();
            beginning.SignalAndWait(bound);
            Assert.IsTrue(reading.Wait(bound));
            var letting = Begun(() => parts.RemoveAt(0));
            letting();
            Assert.AreEqual(0, leaving.Disposals, "the value was disposed of as evaluations held it");
            goOn.Set();
            foreach (var join in joins)
                join();
            world.AssertHeldTo();
            made.Dispose();
        }
    }

    public static int Invoked(Func<int> read) =>
        read();

    static FieldInfo Seam(string name) =>
        typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.MadeValuesSeams")!.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// Has something done by the calling thread each time it comes to a seam, while something else is done
    /// </summary>
    static void At(string name, Action act, Action during)
    {
        var seam = Seam(name);
        var thread = Environment.CurrentManagedThreadId;
        seam.SetValue(null, (Action)(() =>
        {
            if (Environment.CurrentManagedThreadId == thread)
                act();
        }));
        try
        {
            during();
        }
        finally
        {
            seam.SetValue(null, null);
        }
    }

    static IObservableCollectionQuery<Made> Filtered(CollectionObserver observer, IReadOnlyList<Made> made, Part gate) =>
        observer.ObserveReadOnlyList(made).ObserveWhere(value => value.Size > gate.Size);

    /// <summary>
    /// The last of a line of observers, each reading what the one before it holds, is busy as the first lets go of a value, which is disposed of as that last one is busy no longer, though nothing more happens to the first
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void AValueTheLastOfALineOfObserversHolds(int readers)
    {
        var world = new World();
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
        var gates = Enumerable.Range(0, readers).Select(i => new Part(world, $"gate {i}", 0)).ToArray();
        var made = Observer(world, "direct").ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        var line = new List<IObservableCollectionQuery<Made>>();
        for (var i = 0; i < readers; ++i)
            line.Add(Filtered(Observer(world, "direct"), i == 0 ? made : line[i - 1], gates[i]));
        var (announcing, goOn) = HoldFirstAnnouncement(line[^1]);
        var leaving = made[1];
        var reading = Begun(() => gates[^1].Size = 3);
        Assert.IsTrue(announcing.Wait(bound));
        Begun(() => parts.RemoveAt(1))();
        Assert.AreEqual(0, leaving.Disposals, "the value was disposed of as the last held it");
        goOn.Set();
        reading();
        Assert.AreEqual(1, leaving.Disposals, "the value was not disposed of as the last held it no longer");
        world.AssertHeldTo([.. made]);
        line.Reverse();
        foreach (var query in line)
            query.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// A reader is busy no longer just as it was found to be busy, so that no thread of it is left to find that anything waits for it, nor does it keep what waited, though nothing more happens to it
    /// </summary>
    [TestMethod]
    public void AReaderBusyNoLongerAsItWasFoundToBe()
    {
        var world = new World();
        var observer = Observer(world, "direct");

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference let()
        {
            using var reader = new Reader { IsArmed = true };
            var own = new Part(world, "own", 1);
            var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
            var maker = Observer(world, "direct");
            using var made = maker.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
            var leaving = made[0];
            var evaluating = Begun(() => observer.ExpressionObserver.Observe(part => reader.Read(made, part.Size), own).Dispose());
            reader.WaitUntilReading();
            var found = 0;
            At("FoundReaderCounted", () =>
            {
                ++found;
                reader.GoOn();
                evaluating();
            }, () => parts.RemoveAt(0));
            Assert.AreEqual(1, found, "the reader was not found busy once");
            Assert.AreEqual(1, leaving.Disposals, "the value was not disposed of");
            return new(maker.ExpressionObserver);
        }

        var maker = let();
        for (var i = 0; i < 3 && maker.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(maker.IsAlive, "the reader keeps what it read");
        GC.KeepAlive(observer);
        world.AssertHeldTo();
    }

    /// <summary>
    /// A note is taken back, another thread having disposed of what it was for, after the maker listed it and before the reader it is left with does, which then keeps neither it nor the maker, though nothing more happens to it
    /// </summary>
    [TestMethod]
    public void ANoteTakenBackAsItIsLeft()
    {
        var world = new World();
        var observer = Observer(world, "direct");

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference let()
        {
            using var reader = new Reader { IsArmed = true };
            var own = new Part(world, "own", 1);
            var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
            var maker = Observer(world, "direct");
            using var made = maker.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
            var leaving = made[0];
            var evaluating = Begun(() => observer.ExpressionObserver.Observe(part => reader.Read(made, part.Size), own).Dispose());
            reader.WaitUntilReading();
            var (listed, disposals) = (0, 0);
            At("ListedNote", () =>
            {
                ++listed;
                reader.GoOn();
                evaluating();
                Begun(() => maker.ExpressionObserver.Observe(part => part.Size, own).Dispose())();
                disposals = leaving.Disposals;
            }, () => parts.RemoveAt(0));
            Assert.AreEqual(1, listed, "a note was not left once");
            Assert.AreEqual(1, disposals, "the other thread did not dispose of the value");
            return new(maker.ExpressionObserver);
        }

        var maker = let();
        for (var i = 0; i < 3 && maker.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(maker.IsAlive, "the reader keeps what it read");
        GC.KeepAlive(observer);
        world.AssertHeldTo();
    }

    /// <summary>
    /// A reader which kept a value waiting is busy no longer as an evaluation of the maker itself holds another let go of since
    /// </summary>
    [TestMethod]
    public void AReaderBusyNoLongerAsTheMakerIsBusy()
    {
        var world = new World();
        using var reader = new Reader { IsArmed = true };
        using var makersReader = new Reader { IsArmed = true };
        var own = new Part(world, "own", 1);
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
        var maker = Observer(world, "direct");
        var made = maker.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        var (first, second) = (made[0], made[1]);
        var observer = Observer(world, "direct");
        var evaluating = Begun(() => observer.ExpressionObserver.Observe(part => reader.Read(made, part.Size), own).Dispose());
        reader.WaitUntilReading();
        parts.RemoveAt(0);
        var evaluatingToo = Begun(() => maker.ExpressionObserver.Observe(part => makersReader.Read(made, part.Size), own).Dispose());
        makersReader.WaitUntilReading();
        parts.RemoveAt(0);
        Assert.AreEqual((0, 0), (first.Disposals, second.Disposals), "values were disposed of as evaluations held them");
        reader.GoOn();
        evaluating();
        Assert.AreEqual(0, second.Disposals, "the value was disposed of as the maker's evaluation held it");
        makersReader.GoOn();
        evaluatingToo();
        Assert.AreEqual((1, 1), (first.Disposals, second.Disposals), "the values were not disposed of once nothing held them");
        made.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// As the readers are looked at, one after another, what lets go of a value passes from one not yet looked at, which is found busy no longer, to one which was looked at before it was busy
    /// </summary>
    [TestMethod]
    public void AValueLetGoOfByOneReaderToAnotherAsTheyAreLookedAt()
    {
        var world = new World();
        using var reader = new Reader();
        var parts = new ObservableRangeCollection<Part>([new(world, "b", 5), new(world, "a", 1)]);
        var gate = new Part(world, "gate", 0);
        var last = Observer(world, "direct");
        var made = Observer(world, "direct").ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        last.ObserveReadOnlyList(made).Dispose();
        var between = Observer(world, "direct").ObserveReadOnlyList(made);
        var filtered = between.ObserveWhere(value => value.Size > gate.Size);
        var (announcing, goOn) = HoldFirstAnnouncement(filtered);
        var query = last.ObserveReadOnlyList(filtered);
        var leaving = made[0];
        var changing = Begun(() => gate.Size = 3);
        Assert.IsTrue(announcing.Wait(bound));
        Action? evaluating = null;
        At("LookedAtReader", () =>
        {
            if (evaluating is not null)
                return;
            reader.IsArmed = true;
            evaluating = Begun(() => last.ExpressionObserver.Observe(part => reader.Read(query, part.Size), gate).Dispose());
            reader.WaitUntilReading();
            goOn.Set();
            changing();
        }, () => parts.RemoveAt(0));
        Assert.IsNotNull(evaluating, "no reader was looked at");
        Assert.AreEqual(0, leaving.Disposals, "the value was disposed of as an evaluation held it");
        reader.GoOn();
        evaluating();
        Assert.AreEqual(1, leaving.Disposals, "the value was not disposed of as the evaluation held it no longer");
        foreach (var each in new[] { query, filtered, between, made })
            each.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// However often a reader is found to have been busy meanwhile, no thread looks again more than once for it, the thread which was busy looking instead
    /// </summary>
    [TestMethod]
    public void AReaderBusyForAnInstantEachTimeItIsLookedAt()
    {
        var world = new World();
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
        var own = new Part(world, "own", 1);
        var reader = Observer(world, "direct");
        using var read = reader.ExpressionObserver.Observe(part => part.Size, own);
        var made = Observer(world, "direct").ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        using var query = reader.ObserveReadOnlyList(made);
        var leaving = made[1];
        var looks = new ConcurrentDictionary<int, int>();
        var left = 20;
        var seam = Seam("FoundNoneCounted");
        seam.SetValue(null, (Action)(() =>
        {
            looks.AddOrUpdate(Environment.CurrentManagedThreadId, 1, (_, count) => count + 1);
            if (Interlocked.Decrement(ref left) >= 0)
                Begun(() => own.Size = left)();
        }));
        try
        {
            parts.RemoveAt(1);
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.IsTrue(left <= 0, "the reader was not busy each time");
        Assert.IsTrue(looks.Values.Max() <= 3, $"one thread looked {looks.Values.Max()} times");
        Assert.AreEqual(1, leaving.Disposals, "the value was not disposed of");
        query.Dispose();
        made.Dispose();
        world.AssertHeldTo();
    }

    public sealed class Faulty(Part part, ConcurrentQueue<string> disposed) :
        IDisposable
    {
        public void Dispose()
        {
            disposed.Enqueue(part.Label);
            if (part.Size == 2)
                throw new InvalidOperationException(part.Label);
            if (part.Size == 3)
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(0);
            }
        }
    }

    /// <summary>
    /// What several observers let go of waits for one reader, and the disposal of some of it throws, or is interrupted, as that reader is busy no longer
    /// </summary>
    [TestMethod]
    public void ValuesOfSeveralWhoseDisposalThrowsWaitForOneReader()
    {
        var world = new World();
        using var reading = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var disposed = new ConcurrentQueue<string>();
        var reported = new ConcurrentQueue<string>();
        var makers = Enumerable.Range(0, 4).Select(i =>
        {
            var options = new ExpressionObserverOptions();
            options.AddConstructedTypeDisposal(typeof(Faulty), typeof(Part), typeof(ConcurrentQueue<string>));
            var observer = new ExpressionObserver(options);
            var collectionObserver = new CollectionObserver(observer);
            void report(object? sender, ObserverUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                reported.Enqueue(e.Exception.Message);
            }
            observer.UnhandledException += report;
            collectionObserver.UnhandledException += report;
            var parts = new ObservableRangeCollection<Part>(Enumerable.Range(0, 4).Select(j => new Part(world, $"{i}{j}", (i + j) % 4)));
            return (Parts: parts, Made: collectionObserver.ObserveReadOnlyList(parts).ObserveSelect(part => new Faulty(part, disposed)));
        }).ToArray();
        var once = 0;
        Func<int> read = () =>
        {
            if (Interlocked.Exchange(ref once, 1) != 0)
                return 0;
            var count = makers.Sum(maker => maker.Made.Count);
            reading.Set();
            goOn.Wait(bound);
            return count;
        };
        var isInterrupted = false;
        var evaluating = Begun(() =>
        {
            Observer(world, "direct").ExpressionObserver.Observe(part => part.Size + Invoked(read), new Part(world, "own", 1));
            try
            {
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                isInterrupted = true;
            }
        });
        Assert.IsTrue(reading.Wait(bound));
        foreach (var (parts, _) in makers)
            parts.Clear();
        Assert.AreEqual(0, disposed.Count, "values were disposed of as an evaluation held them");
        goOn.Set();
        evaluating();
        Assert.AreEqual("00,01,02,03,10,11,12,13,20,21,22,23,30,31,32,33", string.Join(",", disposed.OrderBy(label => label, StringComparer.Ordinal)));
        Assert.AreEqual("02,11,20,33", string.Join(",", reported.OrderBy(label => label, StringComparer.Ordinal)), "what their disposal threw was not reported");
        Assert.IsTrue(isInterrupted, "the interrupt was lost");
        foreach (var (_, made) in makers)
            made.Dispose();
    }

    /// <summary>
    /// A query of another observer holds a value which was let go of, and is read, until it hears that it was, which it does only after others have
    /// </summary>
    [TestMethod]
    [DataRow("a list")]
    [DataRow("a filter")]
    [DataRow("a concatenation's second")]
    [DataRow("a concatenation of lists")]
    public void AValueAQueryHoldsUntilItHears(string kind)
    {
        var world = new World();
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 5)]);
        var gate = new Part(world, "gate", 0);
        var made = Observer(world, "direct").ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
        using var announcing = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        made.CollectionChanged += (_, _) =>
        {
            announcing.Set();
            goOn.Wait(bound);
        };
        var reader = Observer(world, "direct");
        var own = reader.ObserveReadOnlyList(new ObservableRangeCollection<Made>());
        var list = reader.ObserveReadOnlyList(made);
        var query = kind switch
        {
            "a list" => list,
            "a filter" => list.ObserveWhere(value => value.Size > gate.Size),
            "a concatenation's second" => own.ObserveConcat(made),
            _ => own.ObserveConcat(list)
        };
        var leaving = made[1];
        var letting = Begun(() => parts.RemoveAt(1));
        Assert.IsTrue(announcing.Wait(bound));
        Begun(() => Use(query, "held before it heard"))();
        Assert.AreEqual(0, leaving.Disposals);
        goOn.Set();
        letting();
        Assert.AreEqual(1, leaving.Disposals, "the value was not disposed of once the query had heard");
        Use(query, "held at rest");
        foreach (var each in new[] { query, list, own, made }.Distinct())
            each.Dispose();
        world.AssertHeldTo();
    }

    public sealed class Box(IEnumerable<Made> value) :
        INotifyPropertyChanged
    {
        IEnumerable<Made> value = value;

        public IEnumerable<Made> Value
        {
            get => Volatile.Read(ref value);
            set
            {
                Volatile.Write(ref this.value, value);
                PropertyChanged?.Invoke(this, new(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static IEnumerable<object[]> Plays =>
        from mode in modes from count in new[] { 2, 3 } from reentrancy in mode == "direct" ? [0, 30] : new[] { 0 } select new object[] { mode, count, reentrancy };

    /// <summary>
    /// Several threads change what queries of observers in a ring read of each other's made values, each observer reading every other's, through lists, concatenations, selected collections, lists of lists and what a projection reads of a query besides, and build and let go of them, at random, and from within handlers where <paramref name="reentrancy"/>, of a hundred announcements, is not zero
    /// </summary>
    /// <remarks>
    /// Chains are built while no thread changes what they read, since a list an observer does not know is copied before it is listened to
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Plays))]
    public void RingsChangedByManyThreads(string mode, int count, int reentrancy)
    {
        for (var seed = 0; seed < 40; ++seed)
            Play(mode, count, reentrancy, seed);
    }

    static void Play(string mode, int count, int reentrancy, int seed)
    {
        var world = new World();
        var observers = Enumerable.Range(0, count).Select(_ => Observer(world, mode)).ToArray();
        var limit = new Part(world, "limit", 2);
        var parts = observers.Select((_, i) => Enumerable.Range(0, 5).Select(j => new Part(world, $"{i}{j}", j)).ToArray()).ToArray();
        var sources = parts.Select(each => new ObservableRangeCollection<Part>(each.Take(3))).ToArray();
        var accesses = sources.Select(_ => new object()).ToArray();
        var roots = observers.Select((observer, i) => observer.ObserveReadOnlyList(sources[i])).ToArray();
        var made = roots.Select(root => root.ObserveSelect(part => new Made(part))).ToArray();
        var firsts = made.Select(values => values.ObserveFirstOrDefault()).ToArray();
        var boxes = made.Select(values => new Box(values)).ToArray();
        using var building = new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);
        var chains = new (IEnumerable Query, IDisposable[] All)?[8];
        var chainsAccess = new object();
        using var depth = new ThreadLocal<int>();

        (IEnumerable Query, IDisposable[] All) build(int kind, int at, int far)
        {
            var observer = observers[at];
            var other = (at + 1 + far % (count - 1)) % count;
            switch (kind)
            {
                case 0:
                    var list = observer.ObserveReadOnlyList(made[other]);
                    var larger = list.ObserveWhere(value => value.Size > limit.Size);
                    return (larger, [larger, list]);
                case 1:
                    var both = made[at].ObserveConcat(made[other]);
                    var ordered = both.ObserveOrderBy(value => value.Size * (limit.Size > 2 ? -1 : 1));
                    return (ordered, [ordered, both]);
                case 2:
                    var first = firsts[other];
                    var reading = roots[at].ObserveSelect(part => new KeyValuePair<Made?, bool>(first.Evaluation.Result, part.Size > limit.Size));
                    return (reading, [reading]);
                case 3:
                    var boxed = observer.ObserveReadOnlyList(new ObservableRangeCollection<Box>([boxes[other], boxes[at]]));
                    var many = boxed.ObserveSelectMany(box => box.Value);
                    return (many, [many, boxed]);
                default:
                    var near = observers[other].ObserveReadOnlyList(made[at]);
                    var nearer = near.ObserveWhere(value => value.Size >= limit.Size);
                    var distant = observers[(other + 1) % count].ObserveReadOnlyList(nearer);
                    var paired = distant.ObserveSelect(value => new KeyValuePair<Made, bool>(value, value.Size > limit.Size));
                    return (paired, [paired, distant, nearer, near]);
            }
        }

        bool changing(int wait, Action change)
        {
            if (!building.TryEnterReadLock(wait))
                return false;
            try
            {
                change();
            }
            finally
            {
                building.ExitReadLock();
            }
            return true;
        }

        void used(IEnumerable? many, string how)
        {
            foreach (var held in many ?? Array.Empty<object>())
                (held is KeyValuePair<Made?, bool> pair ? pair.Key : held as Made)?.Use(how);
        }

        void drop(int slot)
        {
            (IEnumerable Query, IDisposable[] All)? dropped;
            lock (chainsAccess)
                (dropped, chains[slot]) = (chains[slot], null);
            foreach (var one in dropped?.All ?? [])
                one.Dispose();
        }

        void fill(int slot, Random random)
        {
            lock (chainsAccess)
                if (chains[slot] is not null)
                    return;
            int at, far;
            lock (random)
                (at, far) = (random.Next(count), random.Next(count));
            (IEnumerable Query, IDisposable[] All) chain;
            building.EnterWriteLock();
            try
            {
                chain = build(slot % 5, at, far);
            }
            finally
            {
                building.ExitWriteLock();
            }
            ((INotifyCollectionChanged)chain.Query).CollectionChanged += (_, e) =>
            {
                int roll, what, of, part, value;
                lock (random)
                    (roll, what, of, part, value) = (random.Next(100), random.Next(3), random.Next(count), random.Next(5), random.Next(10));
                used(e.OldItems, $"announced by chain {slot} as let go of");
                used(e.NewItems, $"announced by chain {slot} as taken");
                if (depth.Value >= 2 || roll >= reentrancy)
                    return;
                ++depth.Value;
                if (what == 0)
                    drop(value % chains.Length);
                else if (what == 1)
                    changing(0, () => parts[of][part].Size = value);
                else
                    changing(0, () => limit.Size = value % 5);
                --depth.Value;
            };
            lock (chainsAccess)
                if (chains[slot] is null)
                {
                    chains[slot] = chain;
                    return;
                }
            foreach (var one in chain.All)
                one.Dispose();
        }

        void work(int number)
        {
            var random = new Random(seed * 101 + number);
            for (var i = 0; i < 120; ++i)
            {
                int what, slot, of, part, value;
                lock (random)
                    (what, slot, of, part, value) = (random.Next(16), random.Next(chains.Length), random.Next(count), random.Next(5), random.Next(10));
                if (what < 4)
                    fill(slot, random);
                else if (what == 4)
                    drop(slot);
                else if (what < 10)
                    changing(Timeout.Infinite, () => parts[of][part].Size = value);
                else if (what < 12)
                    changing(Timeout.Infinite, () => limit.Size = value % 5);
                else
                    changing(Timeout.Infinite, () =>
                    {
                        lock (accesses[of])
                            if (what == 12 && sources[of].Count > 1)
                                sources[of].RemoveAt(value % sources[of].Count);
                            else if (what == 13)
                                sources[of].Reset(sources[of].ToArray());
                            else if (sources[of].Count < 8)
                                sources[of].Insert(value % (sources[of].Count + 1), parts[of][part]);
                    });
            }
        }

        foreach (var join in Enumerable.Range(0, 3).Select(number => Begun(() => work(number))).ToArray())
            join();
        foreach (var chain in chains)
            used(chain?.Query, "held at rest");
        for (var slot = 0; slot < chains.Length; ++slot)
            drop(slot);
        world.AssertHeldTo([.. made.SelectMany(values => values)]);
        foreach (var one in firsts.Cast<IDisposable>().Concat(made).Concat(roots))
            one.Dispose();
        world.AssertHeldTo();
    }
}
