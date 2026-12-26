namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ProjectionChangesTakenAtOnce
{
    const int rounds = 200;

    [Soak]
    [DataRow("thread", true)]
    [DataRow("thread", false)]
    [DataRow("marks", true)]
    [DataRow("marks", false)]
    [Timeout(60000)]
    public void ChangesOfElementsOnSeveralThreadsAsTheyArriveAndLeaveEndAsTheSourceIs(string kind, bool observesElementsDirectly)
    {
        var elements = Enumerable.Range(0, 8).Select(i => new ElementChangeClaims.Claimed(6 + i)).ToArray();
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Projected(sourceQuery, kind);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            using var ready = new Barrier(4);
            var changers = Enumerable.Range(0, 3).Select(thread => OnAnotherThread(() =>
            {
                if (!ready.SignalAndWait(patience))
                    return;
                for (var i = 0; i < 20; ++i)
                {
                    var element = elements[(thread * 3 + i) % elements.Length];
                    element.Rank = element.Rank == 5 ? 9 + thread : (i + thread) % 4 == 0 ? 5 : 6 + i % 7;
                    if (kind == "marks" && i % 5 == 0)
                        element.Other = element.Other == 0 ? 2 : 0;
                }
            })).ToArray();
            Assert.IsTrue(ready.SignalAndWait(patience), "the changing threads never came to begin");
            var arriving = elements[round % elements.Length];
            source.Add(arriving);
            source.RemoveAt(source.Count - 1);
            source.Insert(0, arriving);
            source.RemoveAt(0);
            Assert.IsTrue(Task.WaitAll(changers, patience), "the changing threads never finished");
            AssertHolds(source, query, kind, $"in round {round} the projection does not hold what its source does once its elements changed on several threads as one arrived and left");
        }
    }
}
