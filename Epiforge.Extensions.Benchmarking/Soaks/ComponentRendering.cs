namespace Epiforge.Extensions.Blazor.Tests;

public partial class ComponentRendering
{
    [Soak]
    public async Task ChangesFromAnotherThreadWhileTheDispatcherIsIdleRenderTheLastValueOnTheDispatcher()
    {
        using var renderer = new TestRenderer();
        var person = new Person { Name = "Ada" };
        var (cell, _) = await renderer.RenderAsync<NameCell>(CellParameters(person));
        await Task.Run(() =>
        {
            for (var i = 0; i < 100; ++i)
                person.Name = $"Name {i}";
        });
        await renderer.SettleUntilAsync(() => cell.LastName == "Name 99");
        Assert.AreEqual("Name 99", cell.LastName);
        Assert.IsTrue(cell.Renders is > 1 and <= 101);
        Assert.IsFalse(cell.RenderedOffTheDispatcher);
    }
}
