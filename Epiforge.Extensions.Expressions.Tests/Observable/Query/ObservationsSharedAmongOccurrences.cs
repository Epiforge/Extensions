namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;

/// <summary>
/// An element which occurs in a query more than once has one observation, which every occurrence holds a share of and which is disposed of with the last, whichever thread lets go of each
/// </summary>
/// <remarks>
/// Everything a query keeps of the observations it holds is changed only under its lock
/// </remarks>
[TestClass]
public class ObservationsSharedAmongOccurrences
{
    static readonly TimeSpan bound = TimeSpan.FromSeconds(30);
    static readonly FieldInfo attaching = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("Attaching", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo changing = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementObservationSeams")!.GetField("Changing", BindingFlags.Static | BindingFlags.NonPublic)!;

    public sealed class Item(int size) :
        INotifyPropertyChanged
    {
        int handlers;
        PropertyChangedEventHandler? propertyChanged;
        int size = size;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                {
                    propertyChanged += value;
                    ++handlers;
                }
            }
            remove
            {
                lock (this)
                {
                    propertyChanged -= value;
                    --handlers;
                }
            }
        }

        public int Handlers
        {
            get
            {
                lock (this)
                    return handlers;
            }
        }

        public int Size
        {
            get => Volatile.Read(ref size);
            set
            {
                Interlocked.Exchange(ref size, value);
                Volatile.Read(ref propertyChanged)?.Invoke(this, new(nameof(Size)));
            }
        }
    }

    static CollectionObserver Observer(string mode, Action<ObserverUnhandledExceptionEventArgs> reported)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = false, UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) => reported(e);
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) => reported(e);
        return observer;
    }

    static IDisposable Over(string kind, IObservableCollectionQuery<Item> items, Item limit) =>
        kind is "Where" ? items.ObserveWhere(item => item.Size > limit.Size) : items.ObserveSelect(item => item.Size > limit.Size);

    /// <summary>
    /// One thread takes a change which takes away one of an element's two occurrences as another disposes of the query, each letting go of its share at once
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("Where", "accelerated")]
    [DataRow("Where", "graph")]
    [DataRow("Select", "accelerated")]
    [DataRow("Select", "graph")]
    public void TwoThreadsLettingGoOfSharesAtOnceLeaveNoObservation(string kind, string mode)
    {
        var world = new World();
        void reported(ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            world.Breach($"reported {e.Kind}: {e.Exception}");
        }
        var limit = new Item(2);
        var part = new Part(world, "part", 8);
        var source = new ObservableRangeCollection<Part>([part, part]);
        var root = Observer(mode, reported).ObserveReadOnlyList(source);
        var made = root.ObserveSelect(each => new Made(each));
        var list = Observer(mode, reported).ObserveReadOnlyList(made);
        var query = kind is "Where" ? (IDisposable)list.ObserveWhere(value => value.Size > limit.Size) : list.ObserveSelect(value => new KeyValuePair<Made, bool>(value, value.Size > limit.Size));
        using var go = new ManualResetEventSlim();
        var arrived = 0;
        var join = MadeValuesHeldOutOfSight.Begun(() =>
        {
            go.Wait(bound);
            query.Dispose();
        });
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            changing.SetValue(null, (Action<object>)(_ =>
            {
                Interlocked.Increment(ref arrived);
                SpinWait.SpinUntil(() => Volatile.Read(ref arrived) > 1, TimeSpan.FromSeconds(1));
                changing.SetValue(null, null);
            }));
            go.Set();
        };
        try
        {
            source.RemoveAt(1);
            join();
        }
        finally
        {
            changing.SetValue(null, null);
        }
        Assert.IsTrue(arrived > 0, "the query was disposed of without letting go of a share");
        list.Dispose();
        source.RemoveAt(0);
        limit.Size = 3;
        made.Dispose();
        root.Dispose();
        world.AssertHeldTo();
        Assert.AreEqual(0, limit.Handlers);
    }

    static IEnumerable<object[]> Changes =>
        from kind in new[] { "Where", "Select" } from mode in new[] { "accelerated", "graph", "accelerated, unobserved" } from change in new[] { "remove", "replace", "reset", "clear", "dispose", "hear again" } select new object[] { kind, mode, change };

    /// <summary>
    /// Whatever takes occurrences away, what the query keeps of the observations it holds, and of the occurrences building an observation of which threw, is changed only with the lock held which guards it
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DynamicData(nameof(Changes))]
    public void WhatAQueryKeepsOfItsObservationsIsChangedOnlyUnderItsLock(string kind, string mode, string change)
    {
        var limit = new Item(2);
        var item = new Item(8);
        var source = new ObservableRangeCollection<Item>([new(5)]);
        var unlocked = 0;
        var changes = 0;
        var root = Observer(mode, e => e.Handled = true).ObserveReadOnlyList(source);
        var query = Over(kind, root, limit);
        if (mode.EndsWith("unobserved", StringComparison.Ordinal))
            attaching.SetValue(null, (Action<object>)(observation =>
            {
                if (observation is IObservableExpression<Item, bool> one && ReferenceEquals(one.Argument, item))
                    throw new InvalidOperationException("the observation could not be built");
            }));
        source.Add(item);
        source.Add(item);
        source.Add(item);
        changing.SetValue(null, (Action<object>)(changed =>
        {
            ++changes;
            var access = changed.GetType().GetField("access", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(changed)!;
            if (!Monitor.IsEntered(access))
                ++unlocked;
        }));
        try
        {
            switch (change)
            {
                case "remove":
                    while (source.Count > 1)
                        source.RemoveAt(source.Count - 1);
                    break;
                case "replace":
                    for (var i = 1; i < source.Count; ++i)
                        source[i] = new(i);
                    break;
                case "reset":
                    source.Reset([new(1)]);
                    break;
                case "clear":
                    source.Clear();
                    break;
                case "hear again":
                    attaching.SetValue(null, null);
                    source.Add(item);
                    source.RemoveAt(1);
                    break;
            }
            query.Dispose();
        }
        finally
        {
            attaching.SetValue(null, null);
            changing.SetValue(null, null);
        }
        root.Dispose();
        Assert.IsTrue(changes > 0, "nothing was let go of");
        Assert.AreEqual(0, unlocked, $"of {changes} changes");
        Assert.AreEqual(0, item.Handlers);
        Assert.AreEqual(0, limit.Handlers);
    }

    /// <summary>
    /// An element which is a structure the query finds by its value, and whose hash throws once it is told to
    /// </summary>
    public readonly struct Hashed(Item item, Func<Exception?> thrown)
    {
        public Item Item =>
            item;

        public override bool Equals(object? obj) =>
            obj is Hashed other && ReferenceEquals(other.Item, item);

        public override int GetHashCode() =>
            thrown() is { } exception ? throw exception : RuntimeHelpers.GetHashCode(item);
    }

    static IEnumerable<object[]> LettingsGo =>
        from kind in new[] { "Where", "Select" } from change in new[] { "remove", "reset", "dispose" } from isInterrupt in new[] { false, true } select new object[] { kind, change, isInterrupt };

    /// <summary>
    /// Where letting go of what a query holds for an occurrence throws, everything else which leaves is let go of and disposed of all the same, what was thrown is told, and the query's locks are let go, so that another thread's change is taken
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DoNotParallelize]
    [DynamicData(nameof(LettingsGo))]
    public void AThrowAsAnOccurrenceIsLetGoOfLeavesNothingHeld(string kind, string change, bool isInterrupt)
    {
        var isThrowing = false;
        Exception? thrown() =>
            Volatile.Read(ref isThrowing) ? isInterrupt ? new ThreadInterruptedException() : new FormatException() : null;
        var reports = new ConcurrentQueue<Exception>();
        void reported(ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            reports.Enqueue(e.Exception);
        }
        var limit = new Item(2);
        var unbuilt = new Item(8);
        var first = new Item(7);
        var last = new Item(6);
        var source = new ObservableRangeCollection<Hashed>([new(first, thrown)]);
        var root = Observer("accelerated", reported).ObserveReadOnlyList(source);
        var query = kind is "Where" ? (IDisposable)root.ObserveWhere(each => each.Item.Size > limit.Size) : root.ObserveSelect(each => each.Item.Size > limit.Size);
        attaching.SetValue(null, (Action<object>)(observation =>
        {
            if (observation is IObservableExpression<Hashed, bool> one && ReferenceEquals(one.Argument.Item, unbuilt))
                throw new InvalidOperationException("the observation could not be built");
        }));
        try
        {
            source.Add(new(unbuilt, thrown));
        }
        finally
        {
            attaching.SetValue(null, null);
        }
        source.Add(new(last, thrown));
        Assert.AreEqual("True,True", string.Join(",", new[] { first, last }.Select(item => item.Handlers > 0)), "an element's observation was not built");
        reports.Clear();
        Exception? caught = null;
        Volatile.Write(ref isThrowing, true);
        try
        {
            switch (change)
            {
                case "remove":
                    source.RemoveRange(0, 3);
                    break;
                case "reset":
                    source.Reset([]);
                    break;
                default:
                    query.Dispose();
                    break;
            }
            Thread.Sleep(0);
        }
        catch (Exception ex)
        {
            caught = ex;
        }
        finally
        {
            Volatile.Write(ref isThrowing, false);
        }
        Assert.AreEqual("0,0", string.Join(",", new[] { first, last }.Select(item => item.Handlers)), "an element which left is still listened to");
        Assert.IsTrue(isInterrupt ? caught is ThreadInterruptedException || reports.Any(report => report is ThreadInterruptedException) : caught is FormatException || reports.Any(report => report is FormatException), $"what was thrown was not told: {caught}");
        var join = MadeValuesHeldOutOfSight.Begun(() =>
        {
            source.Add(new(new(9), thrown));
            query.Dispose();
            root.Dispose();
        });
        join();
        Assert.AreEqual(0, limit.Handlers);
    }

    /// <summary>
    /// One thread changes a list elements of which occur several times as others build queries over it and let go of them; once all is at rest and every query is let go of, nothing listens to an element or to what the lambdas read beside it, as it would were an observation left undisposed
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("Where", "accelerated")]
    [DataRow("Where", "graph")]
    [DataRow("Select", "accelerated")]
    [DataRow("Select", "graph")]
    public void QueriesLetGoOfAsTheyChangeLeaveNoObservation(string kind, string mode)
    {
        var reports = new ConcurrentQueue<string>();
        void reported(ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception}");
        }
        var limit = new Item(2);
        var items = new Item[] { new(8), new(7), new(6) };
        var source = new ObservableRangeCollection<Item>([.. items, .. items]);
        var root = Observer(mode, reported).ObserveReadOnlyList(source);
        IDisposable? announced = null;
        var isEnding = false;
        var joins = Enumerable.Range(0, 2).Select(_ => MadeValuesHeldOutOfSight.Begun(() =>
        {
            while (!Volatile.Read(ref isEnding))
                Interlocked.Exchange(ref announced, null)?.Dispose();
        })).ToArray();
        var random = new Random(17);
        var end = Environment.TickCount64 + 3000;
        while (Environment.TickCount64 < end)
        {
            var query = Over(kind, root, limit);
            ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => Interlocked.CompareExchange(ref announced, query, null);
            switch (random.Next(4))
            {
                case 0:
                    source.RemoveAt(source.Count - 1);
                    break;
                case 1:
                    source[random.Next(source.Count)] = items[random.Next(items.Length)];
                    break;
                case 2:
                    source.Reset([.. items, .. items]);
                    break;
                default:
                    source.Insert(random.Next(source.Count + 1), items[random.Next(items.Length)]);
                    break;
            }
            if (source.Count is < 4 or > 9)
                source.Reset([.. items, .. items]);
            query.Dispose();
        }
        Volatile.Write(ref isEnding, true);
        foreach (var join in joins)
            join();
        announced?.Dispose();
        root.Dispose();
        Assert.AreEqual("", string.Join(Environment.NewLine, reports));
        Assert.AreEqual("0,0,0,0", string.Join(",", items.Append(limit).Select(item => item.Handlers)), "handlers left");
    }
}
