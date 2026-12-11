namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter given a change of an element which leaves the element's membership as it was, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class UnchangedFilterResults
{
    /// <summary>
    /// An element which announces every change, counts its handlers, and can hold a read of its rank part way
    /// </summary>
    public sealed class Held :
        INotifyPropertyChanged
    {
        int armed;
        bool flag;
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        int other;
        int rank;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                Raise(nameof(Flag));
            }
        }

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

        public int Rank
        {
            get
            {
                var value = rank;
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
            }
        }

        /// <summary>
        /// Has the next read of <see cref="Rank"/> take its value and then wait to be released before yielding it
        /// </summary>
        public void ArmRank() =>
            Volatile.Write(ref armed, 1);

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static bool IsObservedDirectly(Held element) =>
        element.Subscribers.Any(subscriber => subscriber.StartsWith("ElementListener", StringComparison.Ordinal) || subscriber.StartsWith("ObservableCollectionElement", StringComparison.Ordinal));

    /// <summary>
    /// Sets the rank of an element on another thread, holding the evaluation that change starts at its read of the rank until the returned task's caller releases it
    /// </summary>
    static Task SetRankHeld(Held element, int rank)
    {
        element.ArmRank();
        var setting = Task.Factory.StartNew(() => element.Rank = rank, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(element.ReadingRank.Wait(patience), "the change of the element's rank was never evaluated");
        return setting;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeWhichLeavesAnElementsMembershipAsItWasDoesNotWaitForTheFilterToFinishAnnouncing(bool observesElementsDirectly)
    {
        var announcing = new Held { Rank = 1 };
        var unchanging = new Held { Rank = 5 };
        var source = new ObservableRangeCollection<Held>(new[] { announcing, unchanging });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => held.Rank > 3);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(unchanging));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        query.CollectionChanged += (sender, e) =>
        {
            entered.Set();
            release.Wait(patience);
        };
        var changing = Task.Factory.StartNew(() => announcing.Rank = 7, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            Assert.IsTrue(entered.Wait(patience), "the filter never announced the element which joined it");
            var unchanged = Task.Factory.StartNew(() => unchanging.Rank = 6, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var finished = unchanged.Wait(TimeSpan.FromSeconds(5));
            release.Set();
            Assert.IsTrue(finished, "a change which left an element's membership as it was waited for a handler of the filter's announcement of another element");
        }
        finally
        {
            release.Set();
            Assert.IsTrue(changing.Wait(patience), "the change which joined an element to the filter never finished");
        }
        Assert.IsTrue(query.SequenceEqual(new[] { announcing, unchanging }));
    }

    [TestMethod]
    [DataRow(true, 6, 1, false)]
    [DataRow(true, 1, 7, true)]
    [DataRow(false, 6, 1, false)]
    [DataRow(false, 1, 7, true)]
    public void AChangeArrivingWhileAnotherOfTheSameElementIsEvaluatedIsTakenAfterIt(bool observesElementsDirectly, int first, int second, bool isMember)
    {
        var element = new Held { Rank = 5 };
        var source = new ObservableRangeCollection<Held>(new[] { element, new Held { Rank = 9 } });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => held.Rank > 3);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        var setting = SetRankHeld(element, first);
        element.Rank = second;
        element.ReleasedRank.Set();
        Assert.IsTrue(setting.Wait(patience), "the first change never finished");
        Assert.AreEqual(isMember, query.Contains(element), "the filter did not hold what the element held once both changes had been taken");
        Assert.AreEqual(isMember ? 2 : 1, query.Count);
        Assert.IsNull(query.OperationFault);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeArrivingWhileAMembershipChangeIsEvaluatedIsTakenAfterItThoughItChangesNothingMore(bool observesElementsDirectly)
    {
        var element = new Held { Rank = 5 };
        var other = new Held { Rank = 9 };
        var source = new ObservableRangeCollection<Held>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => held.Rank > 3);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        var setting = SetRankHeld(element, 1);
        element.Rank = 2;
        element.ReleasedRank.Set();
        Assert.IsTrue(setting.Wait(patience), "the first change never finished");
        Assert.IsTrue(query.SequenceEqual(new[] { other }), "the filter did not hold what the element held once both changes had been taken");
        Assert.IsNull(query.OperationFault);
        element.Rank = 8;
        Assert.IsTrue(query.SequenceEqual(new[] { element, other }), "the filter did not take a change of the element made after both changes had been taken");
    }

    [TestMethod]
    [DataRow(true, 6)]
    [DataRow(true, 1)]
    [DataRow(false, 6)]
    [DataRow(false, 1)]
    public void AnElementRemovedWhileAChangeOfItIsEvaluatedIsNotHeldOrListenedTo(bool observesElementsDirectly, int rank)
    {
        var element = new Held { Rank = 5 };
        var other = new Held { Rank = 9 };
        var source = new ObservableRangeCollection<Held>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => held.Rank > 3);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        var setting = SetRankHeld(element, rank);
        source.Remove(element);
        element.ReleasedRank.Set();
        Assert.IsTrue(setting.Wait(patience), "the change never finished");
        Assert.IsTrue(query.SequenceEqual(new[] { other }), "the filter held an element removed while a change of it was evaluated");
        Assert.AreEqual(1, query.Count);
        Assert.AreEqual(0, element.HandlerCount, "the filter went on listening to an element removed while a change of it was evaluated");
        var announced = 0;
        query.CollectionChanged += (sender, e) => ++announced;
        element.Rank = 2;
        element.Rank = 8;
        Assert.AreEqual(0, announced);
    }

    [TestMethod]
    [DataRow(true, 6)]
    [DataRow(true, 1)]
    [DataRow(false, 6)]
    [DataRow(false, 1)]
    public void AFilterDisposedWhileAChangeOfAnElementIsEvaluatedStopsListening(bool observesElementsDirectly, int rank)
    {
        var element = new Held { Rank = 5 };
        var source = new ObservableRangeCollection<Held>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(held => held.Rank > 3);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        var setting = SetRankHeld(element, rank);
        query.Dispose();
        element.ReleasedRank.Set();
        Assert.IsTrue(setting.Wait(patience), "the change never finished");
        Assert.IsNull(setting.Exception);
        Assert.AreEqual(0, element.HandlerCount, "a disposed filter went on listening to an element a change of which it was evaluating");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseFilterNoLongerThrowsLosesItsFaultThoughItStaysOut(bool observesElementsDirectly)
    {
        var element = new Held { Rank = 0 };
        var other = new Held { Rank = 1 };
        var source = new ObservableRangeCollection<Held>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => 10 / held.Rank > 1);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        Assert.IsNotNull(query.OperationFault, "the filter did not hold the fault its predicate threw for the element");
        Assert.IsTrue(query.SequenceEqual(new[] { other }));
        element.Rank = 20;
        Assert.IsNull(query.OperationFault, "the filter held a fault for an element its predicate no longer threw for, the element's membership being as it was");
        Assert.IsTrue(query.SequenceEqual(new[] { other }));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseFilterStopsThrowingAgainLosesTheFaultAChangeGaveIt(bool observesElementsDirectly)
    {
        var element = new Held { Rank = 20 };
        var other = new Held { Rank = 1 };
        var source = new ObservableRangeCollection<Held>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => 10 / held.Rank > 1);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        element.Rank = 0;
        Assert.IsNotNull(query.OperationFault, "the filter held no fault for an element its predicate began to throw for");
        element.Rank = 20;
        Assert.IsNull(query.OperationFault, "the filter held the fault a change gave an element its predicate no longer threw for, the element's membership being as it was");
        Assert.IsTrue(query.SequenceEqual(new[] { other }));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseFilterStartsThrowingGainsAFaultThoughItStaysOut(bool observesElementsDirectly)
    {
        var element = new Held { Rank = 20 };
        var other = new Held { Rank = 1 };
        var source = new ObservableRangeCollection<Held>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => 10 / held.Rank > 1);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        Assert.IsNull(query.OperationFault);
        Assert.IsTrue(query.SequenceEqual(new[] { other }));
        element.Rank = 0;
        Assert.IsNotNull(query.OperationFault, "the filter held no fault for an element its predicate began to throw for, the element's membership being as it was");
        Assert.IsTrue(query.SequenceEqual(new[] { other }));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseFilterStillThrowsKeepsItsFault(bool observesElementsDirectly)
    {
        var element = new Held { Rank = 0 };
        var source = new ObservableRangeCollection<Held>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => 10 / held.Rank > held.Other);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        var fault = query.OperationFault;
        Assert.IsNotNull(fault, "the filter did not hold the fault its predicate threw for the element");
        element.Other = 3;
        Assert.AreSame(fault, query.OperationFault, "the filter changed its fault for an element its predicate threw the same for again");
        Assert.AreEqual(0, query.Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeWhichLeavesAMembershipAsItWasButReadsOtherMembersIsHeededAfterward(bool observesElementsDirectly)
    {
        var element = new Held { Flag = true, Rank = 1, Other = 1 };
        var source = new ObservableRangeCollection<Held>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(held => held.Flag ? held.Rank > 3 : held.Other > 3);
        Assert.AreEqual(observesElementsDirectly, IsObservedDirectly(element));
        element.Flag = false;
        Assert.AreEqual(0, query.Count);
        element.Other = 5;
        Assert.IsTrue(query.SequenceEqual(new[] { element }), "the filter did not heed a member its predicate read after a change which left the element's membership as it was");
        element.Rank = 9;
        element.Other = 1;
        Assert.AreEqual(0, query.Count, "the filter did not heed a member its predicate read after a change which left the element's membership as it was");
    }
}
