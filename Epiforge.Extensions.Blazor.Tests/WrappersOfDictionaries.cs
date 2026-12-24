namespace Epiforge.Extensions.Blazor.Tests;

/// <summary>
/// The count of a read-only wrapper of a dictionary is followed as the dictionary's own is, however the wrapper is reached
/// </summary>
[TestClass]
public class WrappersOfDictionaries
{
    sealed class Holder(ReadOnlyObservableRangeDictionary<string, int> contents)
    {
        public readonly ReadOnlyObservableRangeDictionary<string, int> Field = contents;

        public ReadOnlyObservableRangeDictionary<string, int> Property { get; } = contents;
    }

    [TestMethod]
    [DataRow("a local of the dictionary")]
    [DataRow("a local of the wrapper")]
    [DataRow("a local of its interface")]
    [DataRow("a property")]
    [DataRow("a field")]
    public void ACountIsFollowed(string way)
    {
        var (manager, component) = Managers.CreateInitialized();
        var dictionary = new ObservableDictionary<string, int> { ["first"] = 1 };
        using var wrapper = new ReadOnlyObservableRangeDictionary<string, int>(dictionary);
        IReadOnlyObservableRangeDictionary<string, int> promised = wrapper;
        var holder = new Holder(wrapper);
        int read()
        {
            var count = way switch
            {
                "a local of the dictionary" => manager.Observed(() => dictionary.Count),
                "a local of the wrapper" => manager.Observed(() => wrapper.Count),
                "a local of its interface" => manager.Observed(() => promised.Count),
                "a property" => manager.Observed(() => holder.Property.Count),
                _ => manager.Observed(() => holder.Field.Count)
            };
            manager.NotifyCycleEnded();
            return count;
        }
        Assert.AreEqual(1, read());
        dictionary.Add("second", 2);
        Assert.AreEqual(1, component.StateHasChangedCalls);
        Assert.AreEqual(2, read());
        dictionary.Remove("first");
        Assert.AreEqual(2, component.StateHasChangedCalls);
        Assert.AreEqual(1, read());
        dictionary.Clear();
        Assert.AreEqual(3, component.StateHasChangedCalls);
        Assert.AreEqual(0, read());
    }
}
