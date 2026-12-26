namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ElementChangesWithMarks
{
    const int rounds = 200;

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

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeNotHeededWhileAnotherThreadEntersTheOperandReadingItIsTaken(bool observesElementsDirectly)
    {
        var element = new Marked(5, -1);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank > 4 ? 1 : 9;
            var other = element.Other >= 0 ? -1 : 0;
            Together(() => element.Rank = rank, () => element.Other = other);
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once a member read in an operand not entered changed as another thread entered or left the operand");
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsItsElementArrivesIsTaken(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Marked>(new[] { new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var arriving = new Marked(round % 2 == 0 ? 5 : 1, 0);
            var changed = round % 2 == 0 ? 1 : 7;
            Together(() => arriving.Rank = changed, () => source.Add(arriving));
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once an element arrived as another thread changed it");
            source.Remove(arriving);
        }
    }

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsAnotherOccurrenceOfItsElementArrivesIsTaken(bool observesElementsDirectly)
    {
        var element = new Marked(5, 0);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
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

    [Soak]
    [DataRow(true, "grow")]
    [DataRow(true, "reset")]
    [DataRow(false, "grow")]
    [DataRow(false, "reset")]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsElementsArriveInNumbersIsTaken(bool observesElementsDirectly, string change)
    {
        var element = new Marked(5, 0);
        var others = new[] { new Marked(7, 0), new Marked(2, 0) };
        var source = new ObservableRangeCollection<Marked>(new[] { element }.Concat(others));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var arriving = Enumerable.Range(0, 12).Select(i => new Marked(i % 10, i % 3 - 1)).ToList();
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

    [Soak]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsItsElementLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var element = new Marked(5, 0);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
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
