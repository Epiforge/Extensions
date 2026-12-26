namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class TotalsPastTheRange
{
    [Soak]
    [DataRow("sum")]
    [DataRow("average")]
    public void TotalsBuiltAndLetGoOfAsTheirValuesPassTheRangeEndRight(string scalar)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        };
        var values = new ObservableRangeCollection<decimal>([1, 2, 3]);
        using var query = observer.ObserveReadOnlyList(values);
        Exception? thrown = null;
        var changing = new Thread(() =>
        {
            try
            {
                for (var i = 0; i < 500; ++i)
                {
                    values[0] = decimal.MaxValue;
                    values.Add(decimal.MaxValue);
                    values[0] = 1;
                    values.RemoveAt(3);
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }) { IsBackground = true };
        changing.Start();
        var totals = new List<IObservableScalarQuery<decimal>>();
        for (var i = 0; i < 40; ++i)
        {
            var offset = i;
            var total = scalar == "sum" ? query.ObserveSum(value => value + offset - offset) : query.ObserveAverage(value => value + offset - offset);
            if (i % 2 == 0)
                total.Dispose();
            else
                totals.Add(total);
        }
        Assert.IsTrue(changing.Join(TimeSpan.FromSeconds(60)), "the changes never ended");
        Assert.IsNull(thrown);
        foreach (var total in totals)
        {
            Assert.AreEqual((null, scalar == "sum" ? 6 : 2), total.Evaluation);
            total.Dispose();
        }
        Assert.AreEqual(string.Empty, string.Join("; ", reports.Distinct()));
    }
}
