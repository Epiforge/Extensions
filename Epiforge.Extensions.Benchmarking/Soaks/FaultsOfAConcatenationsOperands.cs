namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class FaultsOfAConcatenationsOperands
{
    /// <summary>
    /// Two threads fault and clear the two operands at once while a third builds queries over the concatenation, after which each reports the faults its operands are left with
    /// </summary>
    [Soak]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsBuiltOverAConcatenationReportsTheFaultsLeftByTwoThreads(bool direct)
    {
        for (var round = 0; round < 60; ++round)
        {
            var observer = ElementObservation.Observer(direct);
            var elements = new[] { new Keyed("one", 3), new Keyed("two", 3) };
            var filters = elements.Select(element => observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([element])).ObserveWhere(held => 10 / (held.Key - 1) > 100)).ToArray();
            using var concatenated = filters[0].ObserveConcat(filters[1]);
            using var before = concatenated.ObserveSkip(0);
            var ends = new[] { (round & 1) != 0, (round & 2) != 0 };
            using var start = new ManualResetEventSlim();
            var toggling = Enumerable.Range(0, 2).Select(side => new Thread(() =>
            {
                start.Wait();
                for (var i = 0; i < 100; ++i)
                    elements[side].Key = i % 2 == 0 ? 1 : 3;
                elements[side].Key = ends[side] ? 1 : 3;
            }) { IsBackground = true }).ToArray();
            var built = new List<IObservableCollectionQuery<Keyed>>();
            var building = new Thread(() =>
            {
                start.Wait();
                for (var i = 0; i < 10; ++i)
                    built.Add(concatenated.ObserveSlice(..(i + 1)));
            }) { IsBackground = true };
            var threads = toggling.Append(building).ToArray();
            foreach (var thread in threads)
                thread.Start();
            start.Set();
            foreach (var thread in threads)
                Assert.IsTrue(thread.Join(patience), "a thread never finished");
            var expected = ends.Count(isFaulted => isFaulted);
            foreach (var query in built.Append(before).Append(concatenated))
                Assert.AreEqual(expected, query.OperationFault switch { null => 0, AggregateException aggregate => aggregate.InnerExceptions.Count, _ => 1 }, $"in round {round}, {query} reported {query.OperationFault}");
            foreach (var query in built)
                query.Dispose();
        }
    }
}
