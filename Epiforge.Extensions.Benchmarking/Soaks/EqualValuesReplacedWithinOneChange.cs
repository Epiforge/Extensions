namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class EqualValuesReplacedWithinOneChange
{
    [Soak, Timeout(60000)]
    [DataRow("default")]
    [DataRow("graph")]
    public async Task ChangesOnSeveralThreadsLeaveNothingMarkedAndShowNothingDisposedOf(string route)
    {
        Bucket.Forget();
        var retiring = Retiring;
        var models = Enumerable.Range(0, 4).Select(_ => new Model { Value = 10 }).ToList();
        var observer = Observer(route);
        var observations = models.Select(model => observer.Observe((Model x) => new Bucket(x.Value - x.Value % 10), model)).ToList();
        await Task.WhenAll(models.Select(model => Task.Run(() =>
        {
            for (var i = 0; i < 2000; ++i)
                model.Value = 10 + i % 10;
        }))).ConfigureAwait(false);
        foreach (var observation in observations)
            Assert.AreEqual((10, 0), (observation.Evaluation.Result!.Number, observation.Evaluation.Result!.Disposed));
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
        foreach (var observation in observations)
            observation.Dispose();
        Assert.IsTrue(Bucket.Made.All(made => made.Disposed == 1), "a value was not disposed of once");
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
    }
}
