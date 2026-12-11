namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter given a change of an element on one thread while, on another, the element arrives, another occurrence of it arrives, what the filter keeps its elements by is made anew, or the element's place leaves, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ElementChangesWithNoLock
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 200;

    static void AssertHolds(ObservableRangeCollection<ElementChangeClaims.Claimed> source, IObservableCollectionQuery<ElementChangeClaims.Claimed> query, string message)
    {
        CollectionAssert.AreEqual(source.Where(claimed => claimed.Rank > 4).ToList(), query.ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    static Task OnAnotherThread(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Sets the rank of an element on another thread, holding the evaluation that change starts at its read of the rank until the caller releases it
    /// </summary>
    static Task SetRankHeld(ElementChangeClaims.Claimed element, int rank)
    {
        element.ArmRank();
        var setting = OnAnotherThread(() => element.Rank = rank);
        Assert.IsTrue(element.ReadingRank.Wait(patience), "the change of the element's rank was never evaluated");
        return setting;
    }

    /// <summary>
    /// Runs one step on another thread and one on this one, each beginning as the other does, and waits for both
    /// </summary>
    static void Together(Action there, Action here)
    {
        using var ready = new Barrier(2);
        var other = OnAnotherThread(() =>
        {
            if (ready.SignalAndWait(patience))
                there();
        });
        Assert.IsTrue(ready.SignalAndWait(patience), "the other thread never came to begin its step");
        here();
        Assert.IsTrue(other.Wait(patience), "the step on the other thread never finished");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherOccurrenceArrivingWhileAChangeOfItsElementIsEvaluatedIsKeptRight(bool observesElementsDirectly)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var holding = SetRankHeld(element, 1);
        try
        {
            source.Add(element);
        }
        finally
        {
            element.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
        AssertHolds(source, query, "the filter does not hold what its source does once the change of an element made as another occurrence of it arrived was taken");
        element.Rank = 6;
        AssertHolds(source, query, "the filter did not take a change of an element with two occurrences");
        source.RemoveAt(0);
        element.Rank = 2;
        AssertHolds(source, query, "the filter did not take a change of an element whose other occurrence left");
    }

    [TestMethod]
    [DataRow(true, "grow")]
    [DataRow(true, "reset")]
    [DataRow(false, "grow")]
    [DataRow(false, "reset")]
    public void ElementsArrivingInNumbersWhileAChangeIsEvaluatedLoseNoChange(bool observesElementsDirectly, string change)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var arriving = Enumerable.Range(0, 40).Select(i => new ElementChangeClaims.Claimed(i % 10)).ToList();
        var holding = SetRankHeld(element, 1);
        try
        {
            if (change == "grow")
                source.AddRange(arriving);
            else
                source.Reset(new[] { element }.Concat(arriving));
        }
        finally
        {
            element.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
        AssertHolds(source, query, "the filter does not hold what its source does once the change made as elements arrived was taken");
        element.Rank = 9;
        for (var i = 0; i < arriving.Count; i += 3)
            arriving[i].Rank = 9 - arriving[i].Rank;
        AssertHolds(source, query, "the filter did not take changes of its elements after they arrived in numbers");
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void APlaceLeavingWhileAChangeOfItsElementIsEvaluatedLosesNoLaterChange(bool observesElementsDirectly, bool comesBack)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var holding = SetRankHeld(element, 1);
        try
        {
            source.RemoveAt(0);
            if (comesBack)
                source.Add(element);
        }
        finally
        {
            element.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
        AssertHolds(source, query, "the filter does not hold what its source does once the change made as the element's place left was taken");
        element.Rank = 8;
        AssertHolds(source, query, "the filter did not take a later change of the element");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsItsElementArrivesIsTaken(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var arriving = new ElementChangeClaims.Claimed(round % 2 == 0 ? 5 : 1);
            var changed = round % 2 == 0 ? 1 : 7;
            Together(() => arriving.Rank = changed, () => source.Add(arriving));
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once an element arrived as another thread changed it");
            source.Remove(arriving);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsAnotherOccurrenceOfItsElementArrivesIsTaken(bool observesElementsDirectly)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var changed = element.Rank > 4 ? 1 : 7;
            Together(() => element.Rank = changed, () => source.Add(element));
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once another occurrence of an element arrived as another thread changed it");
            source.RemoveAt(source.Count - 1);
            element.Rank = changed > 4 ? 1 : 7;
            AssertHolds(source, query, $"in round {round} the filter did not take a change of an element whose other occurrence left");
        }
    }

    [TestMethod]
    [DataRow(true, "grow")]
    [DataRow(true, "reset")]
    [DataRow(false, "grow")]
    [DataRow(false, "reset")]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsElementsArriveInNumbersIsTaken(bool observesElementsDirectly, string change)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var others = new[] { new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element }.Concat(others));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var arriving = Enumerable.Range(0, 12).Select(i => new ElementChangeClaims.Claimed(i % 10)).ToList();
            var changed = element.Rank > 4 ? 1 : 7;
            Together(() => element.Rank = changed, () =>
            {
                if (change == "grow")
                    source.AddRange(arriving);
                else
                    source.Reset(new[] { element }.Concat(others).Concat(arriving));
            });
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once elements arrived in numbers as another thread changed one");
            source.RemoveRange(3, arriving.Count);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsItsElementLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var element = new ElementChangeClaims.Claimed(5);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(new[] { element, new ElementChangeClaims.Claimed(7), new ElementChangeClaims.Claimed(2) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(claimed => claimed.Rank > 4);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var changed = element.Rank > 4 ? 1 : 7;
            Together(() => element.Rank = changed, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once an element left and came back as another thread changed it");
        }
    }
}
