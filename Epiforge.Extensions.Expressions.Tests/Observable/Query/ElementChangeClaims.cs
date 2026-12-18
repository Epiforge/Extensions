namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query given changes of its elements on several threads at once, or on the thread already evaluating for one, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ElementChangeClaims
{
    /// <summary>
    /// An element which announces every change, records what subscribes to it, counts its handlers, and can hold a read of its rank part way or change another of its members as its rank is read
    /// </summary>
    public sealed class Claimed :
        INotifyPropertyChanged
    {
        public Claimed(int rank, int other = 0)
        {
            this.rank = rank;
            this.other = other;
        }

        int armed;
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        int other;
        Claimed? partner;
        int rank;
        int reentering;
        int reenteringOther;
        int throwOnRemove;
        readonly List<ClaimedRemovalException> removals = [];

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public int Other
        {
            get => other;
            set
            {
                other = value;
                Raise(nameof(Other));
            }
        }

        public Claimed? Partner
        {
            get => partner;
            set
            {
                partner = value;
                Raise(nameof(Partner));
            }
        }

        public int Rank
        {
            get
            {
                var value = rank;
                if (Interlocked.Exchange(ref reentering, 0) == 1)
                    Other = reenteringOther;
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    ReadingRank.Set();
                    ReleasedRank.Wait(patience);
                }
                return value;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        public ManualResetEventSlim ReadingRank { get; } = new();

        public ManualResetEventSlim ReleasedRank { get; } = new();

        /// <summary>
        /// Gets the name of the type of the target of each handler added, in the order they were added
        /// </summary>
        public ConcurrentQueue<string> Subscribers { get; } = new();

        /// <summary>
        /// Gets or sets where what the element throws as a handler is removed is kept
        /// </summary>
        internal ThrownOnPurpose? OnPurpose { get; set; }

        /// <summary>
        /// Gets what removing a handler threw each time it did, in order
        /// </summary>
        public IReadOnlyList<ClaimedRemovalException> Removals
        {
            get
            {
                lock (removals)
                    return [.. removals];
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Subscribers.Enqueue(value?.Target?.GetType().Name ?? string.Empty);
                lock (this)
                {
                    handlers += value;
                    ++handlerCount;
                }
            }
            remove
            {
                lock (this)
                {
                    handlers -= value;
                    --handlerCount;
                }
                if (Interlocked.Exchange(ref throwOnRemove, 0) == 1)
                {
                    var removal = new ClaimedRemovalException();
                    lock (removals)
                        removals.Add(removal);
                    OnPurpose?.Keep(removal, this);
                    throw removal;
                }
            }
        }

        /// <summary>
        /// Has the next read of <see cref="Rank"/> take its value and then wait to be released before yielding it
        /// </summary>
        public void ArmRank() =>
            Volatile.Write(ref armed, 1);

        /// <summary>
        /// Has the next read of <see cref="Rank"/> set <see cref="Other"/> to the specified value before yielding the rank
        /// </summary>
        public void ReenterOnRankRead(int otherValue)
        {
            reenteringOther = otherValue;
            Volatile.Write(ref reentering, 1);
        }

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /// <summary>
        /// Has the next removal of a handler throw <see cref="ClaimedRemovalException"/> once the handler is removed
        /// </summary>
        public void ThrowOnNextRemove() =>
            Volatile.Write(ref throwOnRemove, 1);

        public override string ToString() =>
            $"({rank}, {other})";
    }

    public sealed class ClaimedRemovalException :
        Exception
    {
    }

    /// <summary>
    /// A value every element's lambda reads, which counts its handlers and can throw as the next one is removed
    /// </summary>
    public sealed class Gate :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        int throwOnRemove;
        readonly List<GateRemovalException> removals = [];

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        /// <summary>
        /// Gets or sets where what the value throws as a handler is removed is kept
        /// </summary>
        internal ThrownOnPurpose? OnPurpose { get; set; }

        /// <summary>
        /// Gets what removing a handler threw each time it did, in order
        /// </summary>
        public IReadOnlyList<GateRemovalException> Removals
        {
            get
            {
                lock (removals)
                    return [.. removals];
            }
        }

        public int Rank { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                {
                    handlers += value;
                    ++handlerCount;
                }
            }
            remove
            {
                lock (this)
                {
                    handlers -= value;
                    --handlerCount;
                }
                if (Interlocked.Exchange(ref throwOnRemove, 0) == 1)
                {
                    var removal = new GateRemovalException();
                    lock (removals)
                        removals.Add(removal);
                    OnPurpose?.Keep(removal, this);
                    throw removal;
                }
            }
        }

        /// <summary>
        /// Has the next removal of a handler throw <see cref="GateRemovalException"/> once the handler is removed
        /// </summary>
        public void ThrowOnNextRemove() =>
            Volatile.Write(ref throwOnRemove, 1);
    }

    public sealed class GateRemovalException :
        Exception
    {
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static bool IsObservedDirectly(Claimed element) =>
        element.Subscribers.Any(subscriber => subscriber.StartsWith("ElementListener", StringComparison.Ordinal) || subscriber.StartsWith("ObservableCollectionElement", StringComparison.Ordinal));

    static Task SetOnAnotherThread(Action set) =>
        Task.Factory.StartNew(set, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Sets the rank of an element on another thread, holding the evaluation that change starts at its read of the rank until the caller releases it
    /// </summary>
    /// <summary>
    /// Sets the rank of an element on another thread with its reading held, without waiting for it to be read, since a query observing its elements itself evaluates one change at a time and one held keeps the others waiting
    /// </summary>
    static Task SetRankArmed(Claimed element, int rank)
    {
        element.ArmRank();
        return SetOnAnotherThread(() => element.Rank = rank);
    }

    static Task SetRankHeld(Claimed element, int rank)
    {
        element.ArmRank();
        var setting = SetOnAnotherThread(() => element.Rank = rank);
        Assert.IsTrue(element.ReadingRank.Wait(patience), "the change of the element's rank was never evaluated");
        return setting;
    }

    static IObservableCollectionQuery<Claimed> Ordering(IObservableCollectionQuery<Claimed> sourceQuery, int keyCount, Expression<Func<Claimed, IComparable>> lastKey)
    {
        var keys = new (Expression<Func<Claimed, IComparable>> selector, bool isDescending)[keyCount];
        for (var i = 0; i < keyCount - 1; ++i)
            keys[i] = (claimed => claimed.Other, false);
        keys[keyCount - 1] = (lastKey, false);
        return sourceQuery.ObserveOrderBy(keys);
    }

    /// <summary>
    /// Builds a query of the specified kind whose lambda reads the rank of its element and the rank of the specified gate
    /// </summary>
    static IDisposable GatedQuery(string kind, IObservableCollectionQuery<Claimed> sourceQuery, Gate gate) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank > gate.Rank),
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank + gate.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)(claimed.Rank + gate.Rank))
        };

    static List<int> Ranks(IEnumerable<Claimed> elements) =>
        elements.Select(claimed => claimed.Rank).ToList();

    [TestMethod]
    [DataRow("where", 1, true, 6, 1)]
    [DataRow("where", 1, true, 1, 7)]
    [DataRow("where", 1, false, 6, 1)]
    [DataRow("where", 1, false, 1, 7)]
    [DataRow("select", 1, true, 6, 1)]
    [DataRow("select", 1, true, 1, 7)]
    [DataRow("select", 1, false, 6, 1)]
    [DataRow("select", 1, false, 1, 7)]
    [DataRow("order by", 1, true, 6, 1)]
    [DataRow("order by", 1, true, 1, 7)]
    [DataRow("order by", 1, false, 6, 1)]
    [DataRow("order by", 1, false, 1, 7)]
    [DataRow("order by", 2, true, 6, 1)]
    [DataRow("order by", 2, true, 1, 7)]
    [DataRow("order by", 2, false, 6, 1)]
    [DataRow("order by", 2, false, 1, 7)]
    [DataRow("order by", 32, true, 6, 1)]
    [DataRow("order by", 32, true, 1, 7)]
    public void AChangeArrivingWhileAnotherOfTheSameElementIsEvaluatedIsTakenAfterIt(string kind, int keyCount, bool observesElementsDirectly, int first, int second)
    {
        var element = new Claimed(5);
        var other = new Claimed(3);
        var source = new ObservableRangeCollection<Claimed>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = kind switch
        {
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank * 10),
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank > 3),
            _ => (IDisposable)Ordering(sourceQuery, keyCount, claimed => claimed.Rank)
        };
        using (query)
        {
            Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
            var setting = SetRankHeld(element, first);
            element.Rank = second;
            element.ReleasedRank.Set();
            Assert.IsTrue(setting.Wait(patience), "the first change never finished");
            if (kind == "select")
                CollectionAssert.AreEqual(new[] { second * 10, 30 }, ((IObservableCollectionQuery<int>)query).ToList(), "the projection did not hold what the element held once both changes had been taken");
            else
                CollectionAssert.AreEqual(Ranks(kind == "where" ? source.Where(claimed => claimed.Rank > 3) : source.OrderBy(claimed => claimed.Rank)), Ranks((IObservableCollectionQuery<Claimed>)query), "the query did not hold what the element held once both changes had been taken");
            element.Rank = 0;
            if (kind == "select")
                CollectionAssert.AreEqual(new[] { 0, 30 }, ((IObservableCollectionQuery<int>)query).ToList(), "the projection did not take a change of the element made after both changes had been taken");
            else
                CollectionAssert.AreEqual(Ranks(kind == "where" ? source.Where(claimed => claimed.Rank > 3) : source.OrderBy(claimed => claimed.Rank)), Ranks((IObservableCollectionQuery<Claimed>)query), "the query did not take a change of the element made after both changes had been taken");
        }
    }

    [TestMethod]
    [DataRow(32, true)]
    [DataRow(33, false)]
    public void AnOrderingObservesItsElementsItselfByUpTo32Keys(int keyCount, bool isObservedDirectly)
    {
        var element = new Claimed(5);
        var source = new ObservableRangeCollection<Claimed>(new[] { element, new Claimed(3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Ordering(sourceQuery, keyCount, claimed => claimed.Rank);
        Assert.AreEqual(isObservedDirectly, IsObservedDirectly(element));
        element.Rank = 1;
        CollectionAssert.AreEqual(new[] { 1, 3 }, Ranks(query));
    }

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    public void AChangeAnEvaluationMakesOfAMemberItAlreadyReadIsTakenAfterIt(string kind, bool observesElementsDirectly)
    {
        var element = new Claimed(5);
        var source = new ObservableRangeCollection<Claimed>(new[] { element, new Claimed(3, 1) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Other + claimed.Rank > 10),
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Other + claimed.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)(claimed.Other + claimed.Rank))
        };
        using (query)
        {
            Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
            element.ReenterOnRankRead(20);
            var setting = SetOnAnotherThread(() => element.Rank = 6);
            Assert.IsTrue(setting.Wait(patience), "a change which changed another member its element's lambda had already read never finished");
            Assert.AreEqual(20, element.Other);
            var held = kind switch
            {
                "where" => ((IObservableCollectionQuery<Claimed>)query).SequenceEqual(new[] { element }),
                "select" => ((IObservableCollectionQuery<int>)query).SequenceEqual(new[] { 26, 4 }),
                _ => ((IObservableCollectionQuery<Claimed>)query).Last() == element
            };
            Assert.IsTrue(held, "the query did not hold what its element held once the change its evaluation made had been taken");
        }
    }

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    public void AChangeOfOneElementDoesNotWaitForAnotherThreadEvaluatingForAnother(string kind, bool observesElementsDirectly)
    {
        var held = new Claimed(5);
        var changing = new Claimed(3);
        var gate = new Gate();
        var source = new ObservableRangeCollection<Claimed>(new[] { held, changing });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = GatedQuery(kind, sourceQuery, gate);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(held));
        var holding = SetRankHeld(held, 6);
        try
        {
            var other = SetOnAnotherThread(() => changing.Rank = 8);
            Assert.IsTrue(other.Wait(TimeSpan.FromSeconds(5)), "a change of one element waited for another thread evaluating for another element");
        }
        finally
        {
            held.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
    }

    [TestMethod]
    [DataRow("where", true, false)]
    [DataRow("select", true, false)]
    [DataRow("order by", true, false)]
    [DataRow("where", true, true)]
    [DataRow("select", true, true)]
    [DataRow("order by", true, true)]
    [DataRow("where", false, false)]
    [DataRow("select", false, false)]
    [DataRow("order by", false, false)]
    [DataRow("where", false, true)]
    [DataRow("select", false, true)]
    [DataRow("order by", false, true)]
    public void AnElementLeavingWhileAChangeOfItIsEvaluatedLeavesNothingHeldOnceTheQueryIsDisposedOf(string kind, bool observesElementsDirectly, bool queryIsDisposed)
    {
        var element = new Claimed(5);
        var other = new Claimed(9);
        var gate = new Gate();
        var source = new ObservableRangeCollection<Claimed>(new[] { element, other });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = GatedQuery(kind, sourceQuery, gate);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        Assert.AreNotEqual(0, gate.HandlerCount, "nothing subscribed to what every element's lambda shares, so this row does not try what it is for");
        var setting = SetRankHeld(element, 6);
        if (queryIsDisposed)
            query.Dispose();
        else
            source.Remove(element);
        element.ReleasedRank.Set();
        Assert.IsTrue(setting.Wait(patience), "the change never finished");
        Assert.AreEqual(0, element.HandlerCount, "the query went on listening to an element which left it while a change of it was evaluated");
        if (!queryIsDisposed)
        {
            var count = kind == "select" ? ((IObservableCollectionQuery<int>)query).Count : ((IObservableCollectionQuery<Claimed>)query).Count;
            Assert.AreEqual(1, count);
            query.Dispose();
        }
        sourceQuery.Dispose();
        Assert.AreEqual(0, gate.HandlerCount, "something the query held of what every element's lambda shares was never let go");
    }

    [TestMethod]
    [DataRow("where", true, false)]
    [DataRow("select", true, false)]
    [DataRow("order by", true, false)]
    [DataRow("where", true, true)]
    [DataRow("select", true, true)]
    [DataRow("order by", true, true)]
    [DataRow("where", false, false)]
    [DataRow("select", false, false)]
    [DataRow("order by", false, false)]
    [DataRow("where", false, true)]
    [DataRow("select", false, true)]
    [DataRow("order by", false, true)]
    public void ManyChangesEvaluatedAtOnceLeaveNothingHeldOnceTheQueryIsDisposedOf(string kind, bool observesElementsDirectly, bool disposedWhileEvaluating)
    {
        const int holderCount = 9;
        var elements = Enumerable.Range(0, holderCount).Select(i => new Claimed(i)).ToList();
        var gate = new Gate();
        var source = new ObservableRangeCollection<Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = GatedQuery(kind, sourceQuery, gate);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(elements[0]));
        Assert.AreNotEqual(0, gate.HandlerCount, "nothing subscribed to what every element's lambda shares, so this row does not try what it is for");
        var settings = elements.Select((element, i) => observesElementsDirectly && i > 0 ? SetRankArmed(element, element.Rank + 10) : SetRankHeld(element, element.Rank + 10)).ToArray();
        if (disposedWhileEvaluating)
            query.Dispose();
        foreach (var element in elements)
            element.ReleasedRank.Set();
        Assert.IsTrue(Task.WaitAll(settings, patience), "the changes never finished");
        if (!disposedWhileEvaluating)
        {
            var count = kind == "select" ? ((IObservableCollectionQuery<int>)query).Count : ((IObservableCollectionQuery<Claimed>)query).Count;
            Assert.AreEqual(holderCount, count);
            query.Dispose();
        }
        sourceQuery.Dispose();
        Assert.AreEqual(0, gate.HandlerCount, "something the query held of what every element's lambda shares was never let go");
    }

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    public void WhatLettingGoOfASharedValueThrowsAsAQueryDisposedOfMidChangeFinishesReachesTheChange(string kind, bool observesElementsDirectly)
    {
        var element = new Claimed(5);
        var gate = new Gate();
        var source = new ObservableRangeCollection<Claimed>(new[] { element, new Claimed(9) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = GatedQuery(kind, sourceQuery, gate);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        var setting = SetRankHeld(element, 6);
        query.Dispose();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(gate);
        using var reported = onPurpose.Expect();
        gate.OnPurpose = onPurpose;
        gate.ThrowOnNextRemove();
        element.ReleasedRank.Set();
        Assert.IsTrue(((IAsyncResult)setting).AsyncWaitHandle.WaitOne(patience), "the change never finished");
        onPurpose.AssertReported(reported, setting.Exception?.InnerException, "the change being evaluated", 1);
        Assert.AreEqual(0, element.HandlerCount);
        sourceQuery.Dispose();
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryWhoseLettingGoOfAnElementObservedApartThrowsStillLetsGoOfEverythingShared(string kind)
    {
        var partner = new Claimed(7);
        var apart = new Claimed(5) { Partner = partner };
        var shared = new Claimed(3);
        var gate = new Gate();
        var source = new ObservableRangeCollection<Claimed>(new[] { apart, shared });
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => (claimed.Partner != null ? claimed.Partner.Rank : claimed.Rank) > gate.Rank),
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => (claimed.Partner != null ? claimed.Partner.Rank : claimed.Rank) + gate.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy((claimed => (IComparable)(claimed.Partner != null ? claimed.Partner.Rank : claimed.Rank), false), (claimed => (IComparable)(claimed.Rank + gate.Rank), false))
        };
        Assert.IsTrue(IsObservedDirectly(shared), "the query did not observe its elements itself, so this row does not try what it is for");
        Assert.AreNotEqual(0, partner.HandlerCount, "nothing observed the element's partner, so this row does not try what it is for");
        shared.Rank = 4;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(partner);
        using var reported = onPurpose.Expect();
        partner.OnPurpose = onPurpose;
        partner.ThrowOnNextRemove();
        var thrown = Caught(query.Dispose);
        onPurpose.AssertReported(reported, thrown, "letting go of the query", 1);
        sourceQuery.Dispose();
        Assert.AreEqual(0, gate.HandlerCount, "something the query held of what every element's lambda shares was never let go, the letting go of an element observed apart having thrown");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryLetsGoOfEverySharedValueThoughLettingGoOfOneThrows(string kind)
    {
        var element = new Claimed(5);
        var first = new Gate();
        var second = new Gate();
        var source = new ObservableRangeCollection<Claimed>(new[] { element, new Claimed(3) });
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank + first.Rank + second.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank + first.Rank + second.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)(claimed.Rank + first.Rank + second.Rank))
        };
        Assert.IsTrue(IsObservedDirectly(element), "the query did not observe its elements itself, so this row does not try what it is for");
        Assert.AreNotEqual(0, first.HandlerCount, "nothing subscribed to the first shared value, so this row does not try what it is for");
        Assert.AreNotEqual(0, second.HandlerCount, "nothing subscribed to the second shared value, so this row does not try what it is for");
        element.Rank = 6;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(first);
        onPurpose.About(second);
        using var reported = onPurpose.Expect();
        first.OnPurpose = onPurpose;
        second.OnPurpose = onPurpose;
        first.ThrowOnNextRemove();
        second.ThrowOnNextRemove();
        var thrown = Caught(query.Dispose);
        onPurpose.AssertReported(reported, thrown, "letting go of the query", 2);
        sourceQuery.Dispose();
        Assert.AreEqual(0, first.HandlerCount, "the query did not let go of the first shared value");
        Assert.AreEqual(0, second.HandlerCount, "the query did not let go of the second shared value, the letting go of the first having thrown");
    }
}
