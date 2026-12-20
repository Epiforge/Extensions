namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Observations of an element which several threads change at once, which must hold what the element holds once nothing is changing
/// </summary>
/// <remarks>
/// The element makes the value it stored visible to other threads before it raises its event, as a source which is not one of this library's must. Like the rows of <see cref="ConstructionDuringChange"/>, these cannot force the interleaving they are after and make the attempt many times, so a row which passes has not met the fault rather than proved its absence
/// </remarks>
[TestClass]
public class ChangesFromSeveralThreads
{
    static readonly TimeSpan duration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// An element which stores a value, makes it visible to other threads and then raises its event
    /// </summary>
    public sealed class Plain :
        INotifyPropertyChanged
    {
        static readonly PropertyChangedEventArgs changed = new(nameof(Value));

        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, changed);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationOfAnElementSeveralThreadsChangeHoldsWhatTheElementHolds(bool useDirectSubscription)
    {
        var elements = new Plain[2];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = new();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observations = new IObservableExpression<Plain, int>[elements.Length];
        for (var i = 0; i < elements.Length; ++i)
            observations[i] = observer.Observe(plain => plain.Value, elements[i]);
        var stale = 0;
        var parked = 0;
        var pausing = false;
        var stop = false;
        Exception? thrown = null;
        using var resume = new ManualResetEventSlim(true);
        var writers = new Thread[4];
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
                        elements[random.Next(elements.Length)].Value = random.Next();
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
            while (stale == 0 && Environment.TickCount64 < deadline)
            {
                Thread.SpinWait(20000);
                resume.Reset();
                Volatile.Write(ref pausing, true);
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) == writers.Length || thrown is not null, patience))
                    throw new TimeoutException("the threads changing the elements never stopped between changes");
                for (var i = 0; i < observations.Length; ++i)
                {
                    var (fault, value) = observations[i].Evaluation;
                    if (fault is not null || value != elements[i].Value)
                        ++stale;
                }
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
        foreach (var observation in observations)
            observation.Dispose();
        Assert.IsNull(thrown, "a thread changing the elements threw");
        Assert.AreEqual(0, stale, "an observation of an element several threads were changing held a value the element no longer had once nothing was changing");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    /// <summary>
    /// An element which stores a value, makes it visible to other threads and then raises its event, and has a second property nothing changes
    /// </summary>
    public sealed class Paired :
        INotifyPropertyChanged
    {
        static readonly PropertyChangedEventArgs changed = new(nameof(Value));

        int value;

        public int Other { get; set; }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, changed);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// An observation begun over an element whose event the registry already has a handler on is added to the registry's list, and one thread changing the element as another begins it must leave it holding what the element holds
    /// </summary>
    /// <remarks>
    /// The observation of the property nothing changes keeps the registration listed without being notified, so the raising thread reaches the new observation's place in the list with nothing of the library's between its store and that read. The thread changing the element waits a varying while before each change, so that over many rounds the change falls at every point of the observation's beginning, and another thread only reads the element, which keeps its value away from the thread changing it. A row which passes has not met the fault rather than proved its absence
    /// </remarks>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationBegunAsAnotherThreadChangesTheElementHoldsWhatTheElementHolds(bool useDirectSubscription)
    {
        var (stale, rounds, thrown) = BeginObservationsAsAnotherThreadChanges(useDirectSubscription, false, TimeSpan.FromSeconds(10));
        Assert.IsNull(thrown, "the thread changing the element threw");
        Assert.AreEqual(0, stale, $"an observation begun as another thread changed the element held a value the element no longer had once nothing was changing, at round {rounds}");
    }

    /// <summary>
    /// An element which counts how often it is read and yields nothing else
    /// </summary>
    public sealed class Counting
    {
        int reads;

        public int Reads =>
            Volatile.Read(ref reads);

        public int Value
        {
            get
            {
                Interlocked.Increment(ref reads);
                return 0;
            }
        }
    }

    /// <summary>
    /// An attachment listed with the direct registry on one thread, as another thread stores a member of the same object and raises its change, either is told of the change or reads the stored value afterward, since one of the two threads sees the other's write
    /// </summary>
    /// <remarks>
    /// The registry is driven by itself, a round at a time: one thread attaches and then reads the member, the other stores it and raises, after a varying wait, and nothing else runs between. Another attachment to the object, for a member nothing changes, keeps its registration shared. Whether the attachment was told is seen by an observation of something else which counts its reads, which the attachment notifies. A row which passes has not met the fault rather than proved its absence
    /// </remarks>
    [TestMethod]
    [Timeout(120000)]
    public void AnAttachmentListedAsAnotherThreadRaisesEitherHearsTheRaiseOrReadsTheStoredValue()
    {
        var assembly = typeof(ExpressionObserver).Assembly;
        var registryType = assembly.GetType("Epiforge.Extensions.Expressions.Observable.DirectSubscriptionRegistry")!;
        var constructor = registryType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
        var registry = constructor.Invoke(constructor.GetParameters().Length == 0 ? [] : [true]);
        var attach = registryType.GetMethod("Attach", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var detach = registryType.GetMethod("Detach", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var observer = ExpressionObserverHelpers.Create(true);
        var counting = new Counting();
        using var observation = observer.Observe(c => c.Value, counting);
        var element = new Paired();
        object Attach(string name) =>
            attach.Invoke(registry, [element, DirectSubscriptionKind.MemberPropertyChanged, name, observation, false, (byte)0])!;
        Attach(nameof(Paired.Other));
        var go = 0;
        var writerDone = 0;
        var attacherDone = 0;
        var readValue = 0;
        var stop = false;
        object? attachment = null;
        var writer = new Thread(() =>
        {
            var random = new Random(1);
            for (var round = 1; ; ++round)
            {
                while (Volatile.Read(ref go) != round)
                    if (Volatile.Read(ref stop))
                        return;
                Thread.SpinWait(random.Next(60));
                element.Value = round;
                Volatile.Write(ref writerDone, round);
            }
        })
        { IsBackground = true };
        var attacher = new Thread(() =>
        {
            for (var round = 1; ; ++round)
            {
                while (Volatile.Read(ref go) != round)
                    if (Volatile.Read(ref stop))
                        return;
                attachment = Attach(nameof(Paired.Value));
                readValue = element.Value;
                Volatile.Write(ref attacherDone, round);
            }
        })
        { IsBackground = true };
        writer.Start();
        attacher.Start();
        var stale = 0;
        var rounds = 0;
        try
        {
            var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(30).TotalMilliseconds;
            for (var round = 1; stale == 0 && Environment.TickCount64 < deadline; ++round)
            {
                var before = counting.Reads;
                Volatile.Write(ref go, round);
                while (Volatile.Read(ref writerDone) != round || Volatile.Read(ref attacherDone) != round)
                {
                }
                if (counting.Reads == before && readValue == round - 1)
                    ++stale;
                detach.Invoke(registry, [attachment]);
                rounds = round;
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            writer.Join(patience);
            attacher.Join(patience);
        }
        Assert.AreEqual(0, stale, $"an attachment listed as another thread raised neither heard the raise nor read the stored value, at round {rounds}");
    }

    /// <summary>
    /// An attachment listed with the graph's registry on one thread, as another thread stores a member of the same object and raises its change, either is told of the change or reads the stored value afterward
    /// </summary>
    /// <remarks>
    /// Driven as the direct registry's row is: one thread attaches a handler and then reads the member, the other stores it and raises, after a varying wait, and nothing else runs between. The first attachment to the object owns its registration and stays, so each round's attachment is listed behind it. A row which passes has not met the fault rather than proved its absence
    /// </remarks>
    [TestMethod]
    [Timeout(120000)]
    public void AGraphAttachmentListedAsAnotherThreadRaisesEitherHearsTheRaiseOrReadsTheStoredValue()
    {
        var assembly = typeof(ExpressionObserver).Assembly;
        var registryType = assembly.GetType("Epiforge.Extensions.Expressions.Observable.SourceNotificationRegistry")!;
        var kindType = assembly.GetType("Epiforge.Extensions.Expressions.Observable.SourceNotificationKind")!;
        var constructor = registryType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
        var registry = constructor.Invoke(constructor.GetParameters().Length == 0 ? [] : [true]);
        var attach = registryType.GetMethod("Attach", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var detach = registryType.GetMethod("Detach", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var propertyChanged = Enum.Parse(kindType, "PropertyChanged");
        var element = new Paired();
        using var observation = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false }).Observe(paired => paired.Value, element);
        var node = observation.GetType().GetField("observableExpression", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(observation)!;
        var heard = 0;
        attach.Invoke(registry, [element, propertyChanged, (Action<object?, EventArgs>)((_, _) => { }), node]);
        Action<object?, EventArgs> hearing = (_, _) => Interlocked.Increment(ref heard);
        var go = 0;
        var writerDone = 0;
        var attacherDone = 0;
        var readValue = 0;
        var stop = false;
        object? attachment = null;
        var writer = new Thread(() =>
        {
            var random = new Random(1);
            for (var round = 1; ; ++round)
            {
                while (Volatile.Read(ref go) != round)
                    if (Volatile.Read(ref stop))
                        return;
                Thread.SpinWait(random.Next(60));
                element.Value = round;
                Volatile.Write(ref writerDone, round);
            }
        })
        { IsBackground = true };
        var attacher = new Thread(() =>
        {
            for (var round = 1; ; ++round)
            {
                while (Volatile.Read(ref go) != round)
                    if (Volatile.Read(ref stop))
                        return;
                attachment = attach.Invoke(registry, [element, propertyChanged, hearing, node]);
                readValue = element.Value;
                Volatile.Write(ref attacherDone, round);
            }
        })
        { IsBackground = true };
        writer.Start();
        attacher.Start();
        var stale = 0;
        var rounds = 0;
        try
        {
            var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(30).TotalMilliseconds;
            for (var round = 1; stale == 0 && Environment.TickCount64 < deadline; ++round)
            {
                var before = Volatile.Read(ref heard);
                Volatile.Write(ref go, round);
                while (Volatile.Read(ref writerDone) != round || Volatile.Read(ref attacherDone) != round)
                {
                }
                if (Volatile.Read(ref heard) == before && readValue == round - 1)
                    ++stale;
                detach.Invoke(registry, [attachment]);
                rounds = round;
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            writer.Join(patience);
            attacher.Join(patience);
        }
        Assert.AreEqual(0, stale, $"an attachment listed as another thread raised neither heard the raise nor read the stored value, at round {rounds}");
    }

    /// <summary>
    /// Begins and ends an observation of an element over and over, for the specified while or until one rests stale, as another thread changes the element at a varying point of each beginning, as <see cref="AnObservationBegunAsAnotherThreadChangesTheElementHoldsWhatTheElementHolds"/> describes; the observation is of a lambda of one parameter, or of one of two whose second is the round, which the observer builds otherwise. Yields how many rested stale, how many rounds were made, and what the thread changing the element threw
    /// </summary>
    public static (int Stale, int Rounds, Exception? Thrown) BeginObservationsAsAnotherThreadChanges(bool useDirectSubscription, bool twoParameters, TimeSpan duration)
    {
        var element = new Paired();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        using var listed = observer.Observe(paired => paired.Other, element);
        var round = 0;
        var changed = 0;
        var stop = false;
        Exception? thrown = null;
        var writer = new Thread(() =>
        {
            try
            {
                var random = new Random(1);
                for (var next = 1; ; ++next)
                {
                    while (Volatile.Read(ref round) != next)
                        if (Volatile.Read(ref stop))
                            return;
                    Thread.SpinWait(random.Next(400));
                    element.Value = next;
                    Volatile.Write(ref changed, next);
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        { IsBackground = true };
        var reader = new Thread(() =>
        {
            var sum = 0;
            while (!Volatile.Read(ref stop))
                sum += element.Value;
            GC.KeepAlive(sum);
        })
        { IsBackground = true };
        writer.Start();
        reader.Start();
        var stale = 0;
        var rounds = 0;
        try
        {
            var deadline = Environment.TickCount64 + (long)duration.TotalMilliseconds;
            while (stale == 0 && thrown is null && Environment.TickCount64 < deadline)
            {
                var next = ++rounds;
                Volatile.Write(ref round, next);
                Exception? fault;
                int value;
                if (twoParameters)
                {
                    using var observation = observer.Observe((paired, offset) => paired.Value + offset, element, next);
                    if (!SpinWait.SpinUntil(() => Volatile.Read(ref changed) == next || thrown is not null, patience))
                        throw new TimeoutException("the thread changing the element never changed it");
                    (fault, value) = observation.Evaluation;
                    value -= next;
                }
                else
                {
                    using var observation = observer.Observe(paired => paired.Value, element);
                    if (!SpinWait.SpinUntil(() => Volatile.Read(ref changed) == next || thrown is not null, patience))
                        throw new TimeoutException("the thread changing the element never changed it");
                    (fault, value) = observation.Evaluation;
                }
                if (fault is not null || value != element.Value)
                    ++stale;
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            writer.Join(patience);
            reader.Join(patience);
        }
        return (stale, rounds, thrown);
    }
}
