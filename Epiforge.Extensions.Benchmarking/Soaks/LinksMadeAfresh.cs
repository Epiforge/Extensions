namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class LinksMadeAfresh
{
    [Soak]
    [DataRow(false)]
    [DataRow(true)]
    public void TwoThreadsChangingWhatElementsLeadToEndWithWhatThereIs(bool directly)
    {
        for (var round = 1; round <= 40; ++round)
        {
            var tally = new Tally();
            var leadings = Enum.GetValues<Leading>();
            var items = new ObservableCollection<Item>(Enumerable.Range(0, 3).Select(at => new Item(new Entity(at + 1), tally, leadings[(at + round) % leadings.Length])));
            using (var source = ElementObservation.Observer(directly).ObserveReadOnlyList(items))
            {
                var built = kinds.Select(kind => Build(kind, directly, source, Through("badge"))).ToArray();
                using var start = new Barrier(2);
                var threads = Enumerable.Range(0, 2).Select(which => Task.Factory.StartNew(() =>
                {
                    var random = new Random(round * 2 + which);
                    start.SignalAndWait();
                    for (var step = 1; step <= 60; ++step)
                    {
                        var item = items[random.Next(items.Count)];
                        if (random.Next(3) == 0)
                            item.Lead(leadings[random.Next(leadings.Length)]);
                        else
                            item.Entity.Rank = (random.Next(1000) * 1000 + step) * 2 + which;
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
                Assert.IsTrue(Task.WaitAll(threads, TimeSpan.FromSeconds(60)), "the threads never finished");
                for (var at = 0; at < items.Count; ++at)
                    items[at].Entity.Rank = at * 11 + round;
                foreach (var one in built)
                {
                    one.Check(items.Select(item => item.Entity.Rank), $"round {round}");
                    one.Dispose();
                }
            }
            Assert.AreEqual(0, tally.Handlers, $"round {round}: a handler was left behind");
        }
    }
}
