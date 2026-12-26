namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class LinksBoxedAfresh
{
    /// <summary>
    /// One thread changes what the links lead to while another leads them elsewhere, and once both are done every value shown is the one there is, with no change made after for it to be learned from
    /// </summary>
    [Soak]
    public void WhatOneThreadChangesWhileAnotherLeadsElsewhereIsShown() =>
        WithinTheBound(() =>
        {
            for (var round = 0; round < 200; ++round)
            {
                var cells = new[] { new Cell(1), new Cell(2) };
                var observer = new ExpressionObserver();
                var items = Enumerable.Range(0, 4).Select(index => new Item(() => new Gauge(cells[index % 2]))).ToArray();
                var observations = items.Select(item => observer.Observe((Item read) => read.Link.Rank, item)).ToArray();
                Exception? thrown = null;
                using var barrier = new Barrier(2);
                var leading = new Thread(() =>
                {
                    try
                    {
                        barrier.SignalAndWait(bound);
                        for (var i = 0; i < 100; ++i)
                        {
                            var to = cells[i / items.Length % 2];
                            items[i % items.Length].Lead(() => new Gauge(to));
                        }
                    }
                    catch (Exception ex)
                    {
                        thrown = ex;
                    }
                })
                { IsBackground = true };
                leading.Start();
                barrier.SignalAndWait(bound);
                for (var i = 0; i < 100; ++i)
                    cells[i % 2].Set(i + 10);
                Assert.IsTrue(leading.Join(bound), "the leading thread did not finish");
                Assert.IsNull(thrown);
                Assert.AreEqual(Held(items.Select(item => item.Link.Rank)), Held(observations.Select(observation => observation.Evaluation.Result)), $"round {round}");
                foreach (var observation in observations)
                    observation.Dispose();
                foreach (var cell in cells)
                    Assert.AreEqual(cell.Adds, cell.Removes, "a handler was left behind");
            }
        });
}
