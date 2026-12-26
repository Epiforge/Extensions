namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Part = MadeValuesHeldByBusyQueries.Part;

public partial class QueriesTakenUpAsTheyChange
{
    static IEnumerable<object[]> Raced =>
        from taker in takers from source in new[] { "select", "where", "concat" } from mode in new[] { "direct", "accelerated" } select new object[] { taker, source, mode };

    /// <summary>
    /// Queries of another observer take up a query again and again as another thread changes it
    /// </summary>
    [Soak]
    [DynamicData(nameof(Raced))]
    public void QueriesTakenUpAsAnotherThreadChangesThemHoldWhatTheyDo(string taker, string kind, string mode)
    {
        const int rounds = 300;
        var first = new ObservableRangeCollection<Part>(Parts(1, 4));
        var second = new ObservableRangeCollection<Part>(Parts(11, 4));
        var source = Source(kind, Observer(mode), first, second);
        var other = Observer(mode);
        using var gate = new Barrier(2);
        Exception? thrown = null;
        var changing = new Thread(() =>
        {
            try
            {
                for (var round = 0; round < rounds; ++round)
                {
                    Assert.IsTrue(gate.SignalAndWait(20000));
                    Thread.SpinWait(round % 60 * 4);
                    Change(round % 3 == 0 ? "add" : round % 3 == 1 ? "remove" : "item", first, round + 1);
                    second[round % 4].Size = round + 1;
                    Assert.IsTrue(gate.SignalAndWait(20000));
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }) { IsBackground = true };
        changing.Start();
        var wrong = new List<string>();
        for (var round = 0; round < rounds; ++round)
        {
            Assert.IsTrue(gate.SignalAndWait(20000), thrown?.ToString());
            using var taking = Take(taker, other, source);
            Assert.IsTrue(gate.SignalAndWait(20000), thrown?.ToString());
            if (Show(source) is var held && Show(taking) is var took && held != took)
                wrong.Add($"round {round}: {took}, not {held}");
        }
        Assert.IsTrue(changing.Join(20000));
        Assert.IsNull(thrown);
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong.Take(5)));
    }
}
